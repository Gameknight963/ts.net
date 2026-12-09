#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/SmallPtrSet.h"
#include "llvm/ADT/STLExtras.h"
#include <cmath>
#include <limits>

namespace {
using namespace mlir;

template<typename Payload, typename Defined>
Value unpackedSource(Operation *pack) {
    auto payload = pack->getOperand(0).getDefiningOp<Payload>();
    auto defined = pack->getOperand(1).getDefiningOp<Defined>();
    if (!payload || !defined || payload->getOperand(0) != defined->getOperand(0)) return {};
    return payload->getOperand(0);
}

struct RemoveScalarRepacks final : PassWrapper<RemoveScalarRepacks, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RemoveScalarRepacks)
    StringRef getArgument() const override { return "tsnet-remove-scalar-repacks"; }
    StringRef getDescription() const override { return "Simplify optional scalar packing and projection"; }

    void runOnOperation() override {
        // Leave CFG simplification and dead projections to the canonicalizer.
        bool changed;
        do {
            changed = false;
            getOperation().walk([&](Operation *op) {
                if (auto select = dyn_cast<arith::SelectOp>(op)) {
                    auto payload = select.getTrueValue().getDefiningOp<tsnet::NumberPayloadOp>();
                    auto pack = payload ? payload->getOperand(0).getDefiningOp<tsnet::NumberPackOp>()
                                        : tsnet::NumberPackOp{};
                    // The true arm only observes a number packed as present.
                    if (pack && pack->getOperand(1) == select.getCondition()) {
                        select.getTrueValueMutable().set(pack->getOperand(0));
                        changed = true;
                    }
                    return;
                }
                Value source;
                if (isa<tsnet::NumberPackOp>(op))
                    source = unpackedSource<tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op);
                else if (isa<tsnet::BooleanPackOp>(op))
                    source = unpackedSource<tsnet::BooleanPayloadOp, tsnet::BooleanDefinedOp>(op);
                else if (isa<tsnet::StringPackOp>(op))
                    source = unpackedSource<tsnet::StringPayloadOp, tsnet::StringDefinedOp>(op);
                if (!source) return;
                op->getResult(0).replaceAllUsesWith(source);
                op->erase();
                changed = true;
            });
        } while (changed);
    }
};

struct IncomingValue {
    Operation *branch;
    unsigned operand;
    Value value() const { return branch->getOperand(operand); }
};

SmallVector<IncomingValue> incomingValues(BlockArgument argument) {
    Block *block = argument.getOwner();
    SmallVector<IncomingValue> inputs;
    llvm::SmallPtrSet<Operation *, 4> branches;
    for (Block *predecessor : block->getPredecessors()) {
        auto *operation = predecessor->getTerminator();
        if (!isa<cf::BranchOp, cf::CondBranchOp>(operation)) return {};
        if (!branches.insert(operation).second) continue;
        auto branch = cast<BranchOpInterface>(operation);
        for (unsigned i = 0; i < operation->getNumSuccessors(); ++i) {
            if (operation->getSuccessor(i) != block) continue;
            auto operands = branch.getSuccessorOperands(i);
            unsigned index = argument.getArgNumber();
            if (index >= operands.size() || operands.isOperandProduced(index)) return {};
            inputs.push_back({operation, operands.getOperandIndex(index)});
        }
    }
    return inputs;
}

bool alwaysTrue(Value value) {
    auto isTrue = [](Value input) {
        IntegerAttr literal;
        return matchPattern(input, m_Constant(&literal)) && literal.getValue().isOne();
    };
    if (isTrue(value)) return true;
    auto argument = dyn_cast<BlockArgument>(value);
    if (!argument || argument.getOwner()->isEntryBlock()) return false;
    auto inputs = incomingValues(argument);
    return !inputs.empty() && llvm::all_of(inputs, [&](const auto &input) { return isTrue(input.value()); });
}

void narrowIntegerCarry(BlockArgument argument, func::FuncOp toInt32) {
    if (!argument.getType().isF64()) return;
    auto converts = [&](Operation *operation) {
        auto call = dyn_cast<func::CallOp>(operation);
        return call && call.getCallee() == toInt32.getSymName();
    };
    SmallVector<arith::SelectOp> selects;
    bool usedAsInteger = false;
    for (auto &use : argument.getUses()) {
        auto *user = use.getOwner();
        if (converts(user)) usedAsInteger = true;
        auto select = dyn_cast<arith::SelectOp>(user);
        if (select && use.getOperandNumber() == 1 && alwaysTrue(select.getCondition()) &&
            llvm::any_of(select.getResult().getUsers(), converts)) {
            selects.push_back(select);
            usedAsInteger = true;
        }
    }
    if (!usedAsInteger) return;

    auto inputs = incomingValues(argument);
    if (inputs.empty()) return;
    struct IntegerInput {
        Value projected;
        int32_t constant = 0;
    };
    SmallVector<IntegerInput> integers;
    for (const auto &input : inputs) {
        auto projection = input.value().getDefiningOp<arith::SIToFPOp>();
        if (projection && projection.getIn().getType().isSignlessInteger(32)) {
            integers.push_back({projection.getIn()});
            continue;
        }
        FloatAttr literal;
        if (!matchPattern(input.value(), m_Constant(&literal))) return;
        double number = literal.getValueAsDouble();
        if (!std::isfinite(number) || number < std::numeric_limits<int32_t>::min() ||
            number > std::numeric_limits<int32_t>::max() || number != std::trunc(number) ||
            (number == 0 && std::signbit(number))) return;
        integers.push_back({{}, static_cast<int32_t>(number)});
    }

    for (auto select : selects) {
        select.getResult().replaceAllUsesWith(argument);
        select.erase();
    }
    SmallVector<Operation *> conversions;
    SmallVector<OpOperand *> floatingUses;
    for (auto &use : argument.getUses())
        if (converts(use.getOwner())) conversions.push_back(use.getOwner());
        else floatingUses.push_back(&use);

    OpBuilder builder(argument.getContext());
    auto oldType = argument.getType();
    argument.setType(builder.getI32Type());
    for (auto [input, integer] : llvm::zip(inputs, integers)) {
        builder.setInsertionPoint(input.branch);
        Value value = integer.projected;
        if (!value) value = builder.create<arith::ConstantIntOp>(input.branch->getLoc(), integer.constant, 32);
        input.branch->setOperand(input.operand, value);
    }
    if (!floatingUses.empty()) {
        builder.setInsertionPointToStart(argument.getOwner());
        Value floated = builder.create<arith::SIToFPOp>(argument.getLoc(), oldType, argument);
        for (auto *use : floatingUses) use->set(floated);
    }
    for (auto *conversion : conversions) {
        conversion->getResult(0).replaceAllUsesWith(argument);
        conversion->erase();
    }
}

struct NarrowIntegerCarries final : PassWrapper<NarrowIntegerCarries, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NarrowIntegerCarries)
    StringRef getArgument() const override { return "tsnet-narrow-integer-carries"; }
    StringRef getDescription() const override { return "Keep exact signed integers across branch edges"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto toInt32 = module.lookupSymbol<func::FuncOp>("__tsnet_int32");
        if (!toInt32 || !toInt32.isExternal() || !toInt32.isPrivate() || toInt32.getNumArguments() != 1 ||
            toInt32.getNumResults() != 1 || !toInt32.getArgumentTypes()[0].isF64() ||
            !toInt32.getResultTypes()[0].isSignlessInteger(32)) return;
        for (auto function : module.getOps<func::FuncOp>())
            for (auto &block : function.getBody())
                if (!block.isEntryBlock())
                    for (auto argument : block.getArguments()) narrowIntegerCarry(argument, toInt32);
    }
};

struct DropUnusedStringProofs final : PassWrapper<DropUnusedStringProofs, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(DropUnusedStringProofs)
    StringRef getArgument() const override { return "tsnet-drop-unused-string-proofs"; }
    StringRef getDescription() const override { return "Remove unused executable methods with unresolved string proofs"; }

    void runOnOperation() override {
        auto module = getOperation();
        for (auto function : llvm::make_early_inc_range(module.getOps<func::FuncOp>())) {
            auto name = function.getSymName();
            if (name == "__tsnet_body" || name == "__tsnet_initialize" || function.isExternal())
                continue;
            if (!function.walk([](tsnet::ProvenStringOp) {
                    return WalkResult::interrupt();
                }).wasInterrupted())
                continue;

            // Inlining may discharge the proof at every call site. Drop the
            // original body only if no calls, delegates, or other uses remain.
            if (SymbolTable::symbolKnownUseEmpty(function, module))
                function.erase();
        }
    }
};
} // namespace

void registerRemoveScalarRepacks() {
    mlir::PassRegistration<RemoveScalarRepacks>();
    mlir::PassRegistration<NarrowIntegerCarries>();
}
void registerDropUnusedStringProofs() { mlir::PassRegistration<DropUnusedStringProofs>(); }

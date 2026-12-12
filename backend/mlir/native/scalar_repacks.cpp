#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/Dominance.h"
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
    unsigned successor;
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
            inputs.push_back({operation, operands.getOperandIndex(index), i});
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

void carryCoercedInteger(BlockArgument argument, func::FuncOp toInt32, DominanceInfo &dominance) {
    if (!argument.getType().isF64()) return;
    Block *header = argument.getOwner();
    BlockArgument flag;
    SmallVector<func::CallOp> conversions;
    for (auto &use : argument.getUses()) {
        auto select = dyn_cast<arith::SelectOp>(use.getOwner());
        if (!select || use.getOperandNumber() != 1) continue;
        auto condition = dyn_cast<BlockArgument>(select.getCondition());
        FloatAttr missing;
        if (!condition || condition.getOwner() != header || (flag && flag != condition) ||
            !matchPattern(select.getFalseValue(), m_Constant(&missing)) || !missing.getValue().isNaN()) continue;
        for (auto *user : select.getResult().getUsers()) {
            auto convert = dyn_cast<func::CallOp>(user);
            if (convert && convert.getCallee() == toInt32.getSymName()) {
                flag = condition;
                conversions.push_back(convert);
            }
        }
    }
    if (conversions.empty() || !dominance.isReachableFromEntry(header)) return;

    struct Edge { IncomingValue input; Value payload, present, integer; };
    SmallVector<Edge> edges;
    bool seed = false, backedge = false;
    for (auto input : incomingValues(argument)) {
        Block *predecessor = input.branch->getBlock();
        if (!dominance.isReachableFromEntry(predecessor)) return;
        auto operands = cast<BranchOpInterface>(input.branch).getSuccessorOperands(input.successor);
        unsigned index = flag.getArgNumber();
        if (index >= operands.size() || operands.isOperandProduced(index)) return;
        Value payload = input.value(), present = input.branch->getOperand(operands.getOperandIndex(index));
        Value integer;
        if (dominance.dominates(header, predecessor)) {
            auto projection = payload.getDefiningOp<arith::SIToFPOp>();
            IntegerAttr defined;
            if (!projection || !projection.getIn().getType().isSignlessInteger(32) ||
                !matchPattern(present, m_Constant(&defined)) || !defined.getValue().isOne()) return;
            integer = projection.getIn();
            backedge = true;
        } else seed = true;
        edges.push_back({input, payload, present, integer});
    }
    if (!seed || !backedge) return;

    // Keep the original number and its presence for nonbitwise uses, including
    // the result of a loop that never enters its body.
    OpBuilder builder(header->getParentOp()->getContext());
    auto carry = header->addArgument(builder.getI32Type(), argument.getLoc());
    for (const auto &edge : edges) {
        auto *branch = edge.input.branch;
        Value integer = edge.integer;
        if (!integer) {
            builder.setInsertionPoint(branch);
            auto loc = branch->getLoc();
            Value nan = builder.create<arith::ConstantOp>(loc, builder.getF64FloatAttr(std::numeric_limits<double>::quiet_NaN()));
            Value number = builder.create<arith::SelectOp>(loc, edge.present, edge.payload, nan);
            integer = builder.create<func::CallOp>(loc, toInt32, ValueRange{number}).getResult(0);
        }
        cast<BranchOpInterface>(branch).getSuccessorOperands(edge.input.successor).append(ValueRange{integer});
    }
    for (auto convert : conversions) {
        convert.getResult(0).replaceAllUsesWith(carry);
        convert.erase();
    }
}

struct NarrowIntegerCarries final : PassWrapper<NarrowIntegerCarries, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NarrowIntegerCarries)
    NarrowIntegerCarries() = default;
    NarrowIntegerCarries(const NarrowIntegerCarries &other) : PassWrapper(other) {}
    Option<bool> coerceSeeds{*this, "coerce-seeds", llvm::cl::desc("Allow hoisting the pure runtime coercion"), llvm::cl::init(false)};
    StringRef getArgument() const override { return "tsnet-narrow-integer-carries"; }
    StringRef getDescription() const override { return "Keep exact signed integers across branch edges"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto toInt32 = module.lookupSymbol<func::FuncOp>("__tsnet_int32");
        if (!toInt32 || !toInt32.isExternal() || !toInt32.isPrivate() || toInt32.getNumArguments() != 1 ||
            toInt32.getNumResults() != 1 || !toInt32.getArgumentTypes()[0].isF64() ||
            !toInt32.getResultTypes()[0].isSignlessInteger(32)) return;
        for (auto function : module.getOps<func::FuncOp>()) {
            DominanceInfo dominance(function);
            for (auto &block : function.getBody()) {
                if (block.isEntryBlock()) continue;
                unsigned count = block.getNumArguments();
                for (unsigned i = 0; i < count; ++i) {
                    auto argument = block.getArgument(i);
                    narrowIntegerCarry(argument, toInt32);
                    if (coerceSeeds) carryCoercedInteger(argument, toInt32, dominance);
                }
            }
        }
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

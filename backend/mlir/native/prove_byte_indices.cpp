#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/StringExtras.h"
#include "llvm/ADT/StringMap.h"
#include <cmath>
#include <limits>
#include <optional>

namespace {
using namespace mlir;
using Bound = std::optional<int64_t>;
constexpr int64_t maxCounter = std::numeric_limits<int32_t>::max();

// Recognize exact nonnegative integers, including f64 values that came
// from an integer calculation. A negative or fractional bound is unknown.
Bound constant(Value value) {
    IntegerAttr integer;
    if (matchPattern(value, m_Constant(&integer))) {
        if (integer.getValue().isNegative() || integer.getValue().getActiveBits() > 31) return {};
        return integer.getValue().getZExtValue();
    }
    FloatAttr floating;
    if (!matchPattern(value, m_Constant(&floating))) return {};
    double number = floating.getValueAsDouble();
    if (!std::isfinite(number) || number < 0 || number > maxCounter || number != std::trunc(number)) return {};
    return static_cast<int64_t>(number);
}

Bound upperBound(Value value, unsigned depth = 8) {
    if (!depth) return {};
    if (auto literal = constant(value)) return literal;
    if (auto call = value.getDefiningOp<func::CallOp>(); call && call.getNumOperands() == 1) {
        if (call.getCallee() == "__tsnet_int32") return constant(call.getOperand(0));
        if (call.getCallee() == "__tsnet_packed_loop_limit") return upperBound(call.getOperand(0), depth - 1);
    }
    if (auto mask = value.getDefiningOp<arith::AndIOp>(); mask && value.getType().isSignlessInteger(32)) {
        auto knownMask = upperBound(mask.getRhs(), depth - 1);
        if (!knownMask) knownMask = upperBound(mask.getLhs(), depth - 1);
        return knownMask;
    }
    if (auto promote = value.getDefiningOp<arith::SIToFPOp>()) return upperBound(promote.getIn(), depth - 1);
    if (auto add = value.getDefiningOp<arith::AddFOp>(); add && add.getFastmath() == arith::FastMathFlags::none) {
        auto left = upperBound(add.getLhs(), depth - 1);
        auto right = upperBound(add.getRhs(), depth - 1);
        if (left && right && *left + *right <= maxCounter) return *left + *right;
    }
    return {};
}

Bound byteLiteralLength(Value array) {
    auto create = array.getDefiningOp<func::CallOp>();
    if (!create || create.getCallee() != "__tsnet_uint8_literal" || create.getNumOperands() != 1) return {};
    auto string = create.getOperand(0).getDefiningOp<tsnet::StringConstantOp>();
    if (!string) return {};
    auto data = string->getAttrOfType<StringAttr>("value").getValue();
    if (data.size() % 2 || data.size() / 2 > maxCounter ||
        !llvm::all_of(data, [](char digit) { return llvm::isHexDigit(digit); })) return {};
    return data.size() / 2;
}

Bound maximumIndex(Value index, Block *use, DominanceInfo &dominance) {
    if (auto known = constant(index)) return known;
    if (auto extend = index.getDefiningOp<arith::ExtSIOp>()) index = extend.getIn();
    auto counter = dyn_cast<BlockArgument>(index);
    if (!counter) return {};
    auto *header = counter.getOwner();
    auto branch = dyn_cast<cf::CondBranchOp>(header->getTerminator());
    if (!branch) return {};
    auto *body = branch.getTrueDest();
    if (body == header || body == branch.getFalseDest() || body->getSinglePredecessor() != header ||
        body->getParent() != use->getParent() || !dominance.dominates(body, use)) return {};
    Value bound;
    if (auto test = branch.getCondition().getDefiningOp<arith::CmpIOp>();
        test && test.getPredicate() == arith::CmpIPredicate::slt && test.getLhs() == index &&
        index.getType().isSignlessInteger(32)) {
        bound = test.getRhs();
    } else if (auto test = branch.getCondition().getDefiningOp<arith::CmpFOp>();
        test && test.getPredicate() == arith::CmpFPredicate::OLT && test.getLhs() == index) {
        bound = test.getRhs();
    }
    if (!bound) return {};
    auto limit = upperBound(bound);
    if (!limit || *limit == 0) return {};

    // The header may reach the limit. Only the true edge establishes an
    // in-bounds index. Check all incoming edges, including backedges.
    bool hasInitialValue = false;
    for (Block *predecessor : header->getPredecessors()) {
        auto edge = dyn_cast<BranchOpInterface>(predecessor->getTerminator());
        if (!edge) return {};
        for (unsigned i = 0; i < edge->getNumSuccessors(); ++i) {
            if (edge->getSuccessor(i) != header) continue;
            auto operands = edge.getSuccessorOperands(i);
            if (counter.getArgNumber() >= operands.size() || operands.isOperandProduced(counter.getArgNumber())) return {};
            Value input = operands[counter.getArgNumber()];
            if (constant(input) == 0) {
                hasInitialValue = true;
                continue;
            }
            if (!dominance.dominates(body, predecessor)) return {};
            if (auto add = input.getDefiningOp<arith::AddIOp>();
                add && add.getLhs() == index && constant(add.getRhs()) == 1) continue;
            if (auto add = input.getDefiningOp<arith::AddFOp>();
                add && add.getFastmath() == arith::FastMathFlags::none &&
                add.getLhs() == index && constant(add.getRhs()) == 1) continue;
            return {};
        }
    }
    return hasInitialValue ? Bound(*limit - 1) : Bound{};
}

struct ProveByteIndices final : PassWrapper<ProveByteIndices, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ProveByteIndices)
    StringRef getArgument() const override { return "tsnet-prove-byte-indices"; }
    StringRef getDescription() const override { return "Prove when a typed byte read is in bounds"; }

    void runOnOperation() override {
        auto module = getOperation();
        llvm::StringMap<Bound> slots;
        module.walk([&](Operation *op) {
            auto name = op->getName().getStringRef();
            if (name != "tsnet.static_initialize" && name != "tsnet.static_write" && name != "tsnet.static_mark") return;
            auto slot = op->getAttrOfType<StringAttr>("slot");
            if (!slot) return;
            Bound length = name == "tsnet.static_initialize" ? byteLiteralLength(op->getOperand(0)) : Bound{};
            auto [entry, fresh] = slots.try_emplace(slot.getValue(), length);
            if (!fresh && entry->second != length) entry->second.reset();
        });

        DominanceInfo dominance;
        llvm::SmallVector<tsnet::NumberDefinedOp> proven;
        module.walk([&](tsnet::NumberDefinedOp present) {
            auto read = present->getOperand(0).getDefiningOp<func::CallOp>();
            if (!read || read.getNumOperands() != 2 ||
                (read.getCallee() != "__tsnet_uint8_read" && read.getCallee() != "__tsnet_uint8_read_index")) return;
            Value array = read.getOperand(0);
            auto length = byteLiteralLength(array);
            if (auto *load = array.getDefiningOp(); load && load->getName().getStringRef() == "tsnet.static_read")
                if (auto slot = load->getAttrOfType<StringAttr>("slot")) length = slots.lookup(slot.getValue());
            if (!length || !*length) return;
            auto upper = maximumIndex(read.getOperand(1), read->getBlock(), dominance);
            if (upper && *upper < *length) proven.push_back(present);
        });
        for (auto present : proven) {
            OpBuilder builder(present);
            auto yes = builder.create<arith::ConstantIntOp>(present.getLoc(), 1, 1);
            present->getResult(0).replaceAllUsesWith(yes.getResult());
            present.erase();
        }
    }
};
}

void registerProveByteIndices() { mlir::PassRegistration<ProveByteIndices>(); }

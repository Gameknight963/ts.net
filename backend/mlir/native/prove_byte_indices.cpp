#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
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

bool isIntrinsic(func::CallOp call, StringRef name, unsigned arity) {
    if (!call || call.getCallee() != name || call.getNumOperands() != arity) return false;
    auto function = SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(call, call.getCalleeAttr());
    return function && function.isExternal() && function.isPrivate();
}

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
    auto call = value.getDefiningOp<func::CallOp>();
    if (isIntrinsic(call, "__tsnet_int32", 1)) return constant(call.getOperand(0));
    if (isIntrinsic(call, "__tsnet_packed_loop_limit", 1)) return upperBound(call.getOperand(0), depth - 1);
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
    if (!isIntrinsic(create, "__tsnet_uint8_literal", 1)) return {};
    auto string = create.getOperand(0).getDefiningOp<tsnet::StringConstantOp>();
    if (!string) return {};
    auto data = string->getAttrOfType<StringAttr>("value").getValue();
    if (data.size() % 2 || data.size() / 2 > maxCounter ||
        !llvm::all_of(data, [](char digit) { return llvm::isHexDigit(digit); })) return {};
    return data.size() / 2;
}

std::pair<Value, int64_t> counterAndOffset(Value value) {
    auto offset = value.getDefiningOp<arith::AddFOp>();
    if (!offset || !value.getType().isF64() || offset.getFastmath() != arith::FastMathFlags::none)
        return {value, 0};
    // The int32-range counter and integral offset add exactly in f64.
    // Integer addition is deliberately excluded because it could wrap.
    if (auto amount = constant(offset.getRhs())) return {offset.getLhs(), *amount};
    if (auto amount = constant(offset.getLhs())) return {offset.getRhs(), *amount};
    return {value, 0};
}

Value loopBound(Value index, Block *use, DominanceInfo &dominance) {
    if (auto extend = index.getDefiningOp<arith::ExtSIOp>()) index = extend.getIn();
    auto [base, readOffset] = counterAndOffset(index);
    auto counter = dyn_cast<BlockArgument>(base);
    if (!counter) return {};
    auto *header = counter.getOwner();
    auto branch = dyn_cast<cf::CondBranchOp>(header->getTerminator());
    if (!branch) return {};
    auto *body = branch.getTrueDest();
    if (body == header || body == branch.getFalseDest() || body->getSinglePredecessor() != header ||
        body->getParent() != use->getParent() || !dominance.dominates(body, use)) return {};
    Value bound;
    if (auto test = branch.getCondition().getDefiningOp<arith::CmpIOp>();
        test && test.getPredicate() == arith::CmpIPredicate::slt && test.getLhs() == base &&
        readOffset == 0 && base.getType().isSignlessInteger(32)) {
        bound = test.getRhs();
    } else if (auto test = branch.getCondition().getDefiningOp<arith::CmpFOp>();
        test && test.getPredicate() == arith::CmpFPredicate::OLT) {
        auto [guardBase, guardOffset] = counterAndOffset(test.getLhs());
        if (guardBase == base && guardOffset >= readOffset) bound = test.getRhs();
    }
    if (!bound) return {};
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
            if (!dominance.dominates(body, predecessor)) {
                if (!constant(input)) return {};
                hasInitialValue = true;
                continue;
            }
            if (constant(input) == 0) continue;
            if (auto add = input.getDefiningOp<arith::AddIOp>();
                add && add.getLhs() == base && constant(add.getRhs()) == 1) continue;
            if (auto add = input.getDefiningOp<arith::AddFOp>();
                add && add.getFastmath() == arith::FastMathFlags::none &&
                add.getLhs() == base && constant(add.getRhs()) == 1) continue;
            return {};
        }
    }
    return hasInitialValue ? bound : Value{};
}

bool isArrayLength(Value bound, Value array) {
    auto length = bound.getDefiningOp<func::CallOp>();
    if (isIntrinsic(length, "__tsnet_packed_loop_limit", 1))
        length = length.getOperand(0).getDefiningOp<func::CallOp>();
    return isIntrinsic(length, "__tsnet_uint8_array_length", 1) && length.getOperand(0) == array;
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
            if (!isIntrinsic(read, "__tsnet_uint8_read", 2) && !isIntrinsic(read, "__tsnet_uint8_read_index", 2)) return;
            Value array = read.getOperand(0);
            auto length = byteLiteralLength(array);
            if (auto *load = array.getDefiningOp(); load && load->getName().getStringRef() == "tsnet.static_read")
                if (auto slot = load->getAttrOfType<StringAttr>("slot")) length = slots.lookup(slot.getValue());
            Value index = read.getOperand(1);
            if (auto literal = constant(index); length && literal && *literal < *length) {
                proven.push_back(present);
                return;
            }
            // Both accepted bounds are exact integers no greater than
            // int.MaxValue, so incrementing on the true edge cannot wrap.
            if (auto bound = loopBound(index, read->getBlock(), dominance)) {
                auto upper = length ? upperBound(bound) : Bound{};
                if (isArrayLength(bound, array) || (upper && *upper <= *length))
                    proven.push_back(present);
            }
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

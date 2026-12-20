#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/DenseSet.h"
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

template <typename Check>
bool checkIncoming(BlockArgument argument, Check check) {
    Block *block = argument.getOwner();
    bool hasIncoming = false;
    for (Block *predecessor : block->getPredecessors()) {
        auto edge = dyn_cast<BranchOpInterface>(predecessor->getTerminator());
        if (!edge) return false;
        for (unsigned i = 0; i < edge->getNumSuccessors(); ++i) {
            if (edge->getSuccessor(i) != block) continue;
            auto operands = edge.getSuccessorOperands(i);
            unsigned index = argument.getArgNumber();
            if (index >= operands.size() || operands.isOperandProduced(index) ||
                !check(operands[index], predecessor)) return false;
            hasIncoming = true;
        }
    }
    return hasIncoming;
}

bool nonnegativeIntegral(Value start) {
    llvm::SmallDenseSet<Value, 32> seen;
    SmallVector<Value, 32> work{start};
    while (!work.empty()) {
        Value value = work.pop_back_val();
        if (!seen.insert(value).second) continue;
        if (seen.size() > 128 || !value.getType().isF64()) return false;
        FloatAttr literal;
        if (matchPattern(value, m_Constant(&literal))) {
            double number = literal.getValueAsDouble();
            // An ordered upper bound rejects NaN and positive infinity.
            if (std::isnan(number) || (number >= 0 && number == std::trunc(number))) continue;
            return false;
        }
        if (auto convert = value.getDefiningOp<arith::UIToFPOp>();
            convert && convert.getIn().getType().isSignlessInteger(32)) continue;
        if (auto argument = dyn_cast<BlockArgument>(value)) {
            // A cycle preserves the invariant only when every incoming
            // definition is part of this proof. Entry parameters are unknown.
            if (argument.getOwner()->isEntryBlock() ||
                !checkIncoming(argument, [&](Value input, Block *) { work.push_back(input); return true; }))
                return false;
        } else if (auto add = value.getDefiningOp<arith::AddFOp>();
            add && add.getFastmath() == arith::FastMathFlags::none) {
            work.append({add.getLhs(), add.getRhs()});
        } else if (auto select = value.getDefiningOp<arith::SelectOp>()) {
            work.append({select.getTrueValue(), select.getFalseValue()});
        } else if (auto payload = value.getDefiningOp<tsnet::NumberPayloadOp>()) {
            auto pack = payload->getOperand(0).getDefiningOp<tsnet::NumberPackOp>();
            if (!pack) return false;
            work.push_back(pack->getOperand(0));
        } else {
            auto call = value.getDefiningOp<func::CallOp>();
            if (isIntrinsic(call, "__tsnet_math_max", 2)) work.append(call.getOperands().begin(), call.getOperands().end());
            else if (!isIntrinsic(call, "__tsnet_uint8_array_length", 1) &&
                     !isIntrinsic(call, "__tsnet_byte_view_length", 1)) return false;
        }
    }
    return true;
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
    if (auto promote = base.getDefiningOp<arith::SIToFPOp>();
        readOffset == 0 && promote && base.getType().isF64() && promote.getIn().getType().isSignlessInteger(32))
        base = promote.getIn();
    auto *header = base.getParentBlock();
    auto branch = dyn_cast<cf::CondBranchOp>(header->getTerminator());
    if (!branch) return {};
    auto *body = branch.getTrueDest();
    if (body == header || body == branch.getFalseDest() || body->getSinglePredecessor() != header ||
        body->getParent() != use->getParent() || !dominance.dominates(body, use)) return {};
    if (auto test = branch.getCondition().getDefiningOp<arith::CmpFOp>();
        test && test.getPredicate() == arith::CmpFPredicate::OLT &&
        test.getFastmath() == arith::FastMathFlags::none) {
        auto [guardBase, guardOffset] = counterAndOffset(test.getLhs());
        if (guardBase == base && guardOffset >= readOffset && nonnegativeIntegral(base)) return test.getRhs();
        return {};
    }

    auto counter = dyn_cast<BlockArgument>(base);
    auto test = branch.getCondition().getDefiningOp<arith::CmpIOp>();
    if (!counter || !test || test.getPredicate() != arith::CmpIPredicate::slt ||
        test.getLhs() != base || readOffset != 0 || !base.getType().isSignlessInteger(32)) return {};
    // Signed integer increments can wrap. Require the increment to run
    // on the true edge, where the counter is strictly below the bound.
    bool hasInitialValue = false;
    bool valid = checkIncoming(counter, [&](Value input, Block *predecessor) {
        if (!dominance.dominates(body, predecessor)) {
            hasInitialValue = true;
            return constant(input).has_value();
        }
        if (constant(input) == 0) return true;
        auto add = input.getDefiningOp<arith::AddIOp>();
        return add && add.getLhs() == base && constant(add.getRhs()) == 1;
    });
    return valid && hasInitialValue ? test.getRhs() : Value{};
}

bool isArrayLength(Value bound, Value array) {
    if (auto convert = bound.getDefiningOp<arith::FPToSIOp>(); convert && bound.getType().isSignlessInteger(32))
        bound = convert.getIn();
    auto length = bound.getDefiningOp<func::CallOp>();
    if (isIntrinsic(length, "__tsnet_packed_loop_limit", 1))
        length = length.getOperand(0).getDefiningOp<func::CallOp>();
    return isIntrinsic(length, "__tsnet_uint8_array_length", 1) && length.getOperand(0) == array;
}

// An integer loop with bound max(0, bytes.length - K) can read counter + R
// without a missing-value result when 0 <= R <= K. Keep this separate from
// loopBound's plain-length proof, which only covers the counter itself.
bool affineByteRead(func::CallOp read, DominanceInfo &dominance) {
    Value index = read.getOperand(1);
    if (!index.getType().isSignlessInteger(64)) return false;
    int64_t offset = 0;
    if (auto add = index.getDefiningOp<arith::AddIOp>()) {
        auto amount = constant(add.getRhs());
        if (!amount) return false;
        index = add.getLhs();
        offset = *amount;
    }
    auto extended = index.getDefiningOp<arith::ExtSIOp>();
    if (!extended || !extended.getIn().getType().isSignlessInteger(32)) return false;
    Value bound = loopBound(index, read->getBlock(), dominance);
    if (!bound) return false;
    auto select = bound.getDefiningOp<arith::SelectOp>();
    if (!select || constant(select.getFalseValue()) != 0) return false;
    Value difference = select.getTrueValue();
    auto comparison = select.getCondition().getDefiningOp<arith::CmpIOp>();
    if (!comparison || comparison.getPredicate() != arith::CmpIPredicate::sgt ||
        comparison.getLhs() != difference || constant(comparison.getRhs()) != 0) return false;
    auto subtract = difference.getDefiningOp<arith::SubIOp>();
    if (!subtract || !subtract.getResult().getType().isSignlessInteger(32)) return false;
    auto displacement = constant(subtract.getRhs());
    return displacement && offset <= *displacement &&
        isArrayLength(subtract.getLhs(), read.getOperand(0));
}

bool inBounds(func::CallOp read, DominanceInfo &dominance, const llvm::StringMap<Bound> &slots) {
    if (affineByteRead(read, dominance)) return true;
    Value array = read.getOperand(0);
    auto length = byteLiteralLength(array);
    if (auto *load = array.getDefiningOp(); load && load->getName().getStringRef() == "tsnet.static_read")
        if (auto slot = load->getAttrOfType<StringAttr>("slot")) length = slots.lookup(slot.getValue());
    Value index = read.getOperand(1);
    if (auto literal = constant(index); length && literal && *literal < *length) return true;
    if (auto bound = loopBound(index, read->getBlock(), dominance)) {
        auto upper = length ? upperBound(bound) : Bound{};
        return isArrayLength(bound, array) || (upper && *upper <= *length);
    }
    return false;
}

void emitIntegerRead(func::CallOp read, func::FuncOp direct,
                     llvm::DenseMap<std::pair<Block *, Value>, Value> &convertedIndices) {
    OpBuilder builder(read);
    Location loc = read.getLoc();
    // inBounds proved an exact, nonnegative index below the CLR array length.
    Value index = read.getOperand(1);
    if (index.getType().isF64()) {
        auto [base, offset] = counterAndOffset(index);
        // The bounds proof also keeps the nonnegative base and its offset
        // within i32. Convert the base once for adjacent reads in this block.
        auto [entry, inserted] = convertedIndices.try_emplace({read->getBlock(), base}, Value{});
        if (inserted) entry->second = builder.create<arith::FPToSIOp>(loc, builder.getI32Type(), base);
        index = entry->second;
        if (offset != 0) {
            Value displacement = builder.create<arith::ConstantIntOp>(loc, offset, 32);
            index = builder.create<arith::AddIOp>(loc, index, displacement);
        }
    } else if (auto extended = index.getDefiningOp<arith::ExtSIOp>();
               extended && extended.getIn().getType().isSignlessInteger(32))
        index = extended.getIn();
    else if (auto add = index.getDefiningOp<arith::AddIOp>(); add) {
        auto extended = add.getLhs().getDefiningOp<arith::ExtSIOp>();
        auto offset = constant(add.getRhs());
        if (extended && extended.getIn().getType().isSignlessInteger(32) && offset) {
            // The bounds proof keeps counter + offset within the CLR array,
            // so the i32 addition cannot wrap on this path.
            Value displacement = builder.create<arith::ConstantIntOp>(loc, *offset, 32);
            index = builder.create<arith::AddIOp>(loc, extended.getIn(), displacement);
        } else
            index = builder.create<arith::TruncIOp>(loc, builder.getI32Type(), index);
    } else
        index = builder.create<arith::TruncIOp>(loc, builder.getI32Type(), index);
    Value byte = builder.create<func::CallOp>(loc, direct, ValueRange{read.getOperand(0), index}).getResult(0);
    Value replacement = byte;
    if (isa<tsnet::NumberType>(read.getResult(0).getType())) {
        Value payload = builder.create<arith::SIToFPOp>(loc, builder.getF64Type(), byte);
        Value present = builder.create<arith::ConstantIntOp>(loc, 1, 1);
        OperationState pack(loc, tsnet::NumberPackOp::getOperationName());
        pack.addOperands({payload, present});
        pack.addTypes(read.getResult(0).getType());
        replacement = builder.create(pack)->getResult(0);
    }
    read.getResult(0).replaceAllUsesWith(replacement);
    read.erase();
}

struct ProveByteIndices final : PassWrapper<ProveByteIndices, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ProveByteIndices)
    ProveByteIndices() = default;
    ProveByteIndices(const ProveByteIndices &other) : PassWrapper(other) {}
    StringRef getArgument() const override { return "tsnet-prove-byte-indices"; }
    StringRef getDescription() const override { return "Prove when a typed byte read is in bounds"; }
    Option<bool> markOnly{*this, "mark-only", llvm::cl::desc("Mark reads for the adjacent-read guard without lowering them"), llvm::cl::init(false)};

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
        auto bytes = tsnet::Uint8ArrayType::get(&getContext());
        auto i32 = IntegerType::get(&getContext(), 32);
        auto direct = module.lookupSymbol<func::FuncOp>("__tsnet_read_typed_byte_at");
        bool canEmitDirect = direct && direct.isExternal() && direct.isPrivate() &&
            direct.getFunctionType() == FunctionType::get(&getContext(), {bytes, i32}, {i32});
        if (canEmitDirect) {
            SmallVector<func::CallOp> reads;
            module.walk([&](func::CallOp read) {
                if (read.getNumOperands() != 2 || read.getNumResults() != 1 ||
                    read.getOperand(0).getType() != bytes) return;
                auto result = read.getResult(0).getType();
                auto key = read.getOperand(1).getType();
                bool number = isa<tsnet::NumberType>(result);
                bool supported = key.isF64() && (number && isIntrinsic(read, "__tsnet_uint8_read", 2) ||
                    result == i32 && isIntrinsic(read, "__tsnet_uint8_read_int", 2));
                supported |= key.isSignlessInteger(64) && (number && isIntrinsic(read, "__tsnet_uint8_read_index", 2) ||
                    result == i32 && isIntrinsic(read, "__tsnet_uint8_read_int_index", 2));
                if (supported && inBounds(read, dominance, slots)) reads.push_back(read);
            });
            if (markOnly)
                for (auto read : reads) read->setAttr("tsnet.skip_byte_window_guard", UnitAttr::get(&getContext()));
            else {
                llvm::DenseMap<std::pair<Block *, Value>, Value> convertedIndices;
                for (auto read : reads) emitIntegerRead(read, direct, convertedIndices);
            }
        }

        if (markOnly) return;

        llvm::SmallVector<tsnet::NumberDefinedOp> proven;
        module.walk([&](tsnet::NumberDefinedOp present) {
            auto read = present->getOperand(0).getDefiningOp<func::CallOp>();
            if ((isIntrinsic(read, "__tsnet_uint8_read_index", 2) ||
                 (!canEmitDirect && isIntrinsic(read, "__tsnet_uint8_read", 2))) &&
                inBounds(read, dominance, slots)) proven.push_back(present);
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

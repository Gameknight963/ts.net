#include "guarded_block.h"
#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/IRMapping.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/STLExtras.h"
#include <cmath>
#include <iterator>
#include <limits>

namespace {
using namespace mlir;

struct Imports {
    func::FuncOp index, toInt32, probe, hasBuffer, readByte;
    func::FuncOp frame, frameNumber, windowPosition, readAt;
    func::FuncOp typedInt, typedWindow, typedReadAt;

    static func::FuncOp find(SymbolTable &symbols, StringRef name, TypeRange arguments, Type result) {
        auto function = symbols.lookup<func::FuncOp>(name);
        return function && function.isExternal() && function.isPrivate() &&
            llvm::equal(function.getArgumentTypes(), arguments) && function.getNumResults() == 1 &&
            function.getResultTypes().front() == result
            ? function : func::FuncOp{};
    }
};

struct ByteWindow {
    Value index, present;
    llvm::SmallVector<std::pair<Operation *, int32_t>, 3> reads;
    llvm::SmallVector<Operation *, 2> receiverLoads;
    int32_t first = 0, last = 0;
};

Value definedIndex(func::CallOp call, Imports &imports) {
    if (call.getCallee() != imports.index.getSymName()) return {};
    auto pack = call.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
    IntegerAttr defined;
    return pack && matchPattern(pack->getOperand(1), m_Constant(&defined)) && !defined.getValue().isZero()
        ? pack->getOperand(0) : Value{};
}

Value indexBase(Value index) {
    // Look for short runs of related indices. Unrelated reads seldom pay for
    // the extra branch and replicated fallback code.
    auto add = index.getDefiningOp<arith::AddFOp>();
    if (!add) return index;
    if (matchPattern(add.getRhs(), m_Constant())) return add.getLhs();
    if (matchPattern(add.getLhs(), m_Constant())) return add.getRhs();
    return index;
}

bool scalar(Operation &op, Imports &imports) {
    if (auto call = dyn_cast<func::CallOp>(op))
        return imports.toInt32 && call.getCallee() == imports.toInt32.getSymName();
    return isa<arith::ConstantOp, arith::SelectOp, arith::AddFOp, arith::SubFOp, arith::MulFOp,
               arith::AddIOp, arith::SubIOp, arith::CmpIOp, arith::CmpFOp, arith::SIToFPOp,
               arith::AndIOp, arith::OrIOp, arith::XOrIOp, arith::ShLIOp, arith::ShRSIOp, arith::ShRUIOp,
               tsnet::NumberPackOp, tsnet::NumberDefinedOp, tsnet::NumberPayloadOp>(op);
}

void versionReads(Block &block, func::CallOp first, Operation *end, Imports &imports,
                  const ByteWindow *window = nullptr, bool keepNullableReads = false, Value buffer = {}) {
    Block *ordinary = block.splitBlock(first->getIterator());
    Block *join = ordinary->splitBlock(std::next(end->getIterator()));
    OpBuilder builder(first.getContext());
    Block *fast = builder.createBlock(ordinary);
    Location location = first.getLoc();
    builder.setInsertionPointToEnd(&block);
    Value receiver = first.getOperand(0);
    if (!buffer)
        buffer = builder.create<func::CallOp>(location, imports.probe, ValueRange{receiver}).getResult(0);
    Value valid, position;
    auto integer = [&](int32_t number) {
        return builder.create<arith::ConstantIntOp>(location, number, 32).getResult();
    };
    if (window) {
        position = builder.create<func::CallOp>(location, imports.windowPosition,
            ValueRange{buffer, window->index, window->present, integer(window->first), integer(window->last)}).getResult(0);
        valid = builder.create<arith::CmpIOp>(location, arith::CmpIPredicate::sge, position, integer(0));
    } else {
        valid = builder.create<func::CallOp>(location, imports.hasBuffer, ValueRange{buffer}).getResult(0);
    }
    builder.create<cf::CondBranchOp>(location, valid, fast, ValueRange{}, ordinary, ValueRange{});

    builder.setInsertionPointToEnd(fast);
    IRMapping mapping;
    Value present = window ? builder.create<arith::ConstantIntOp>(location, 1, 1).getResult() : Value{};
    for (Operation &op : *ordinary) {
        if (window) {
            auto read = llvm::find_if(window->reads, [&](auto item) { return item.first == &op; });
            if (read != window->reads.end()) {
                Value index = position;
                if (read->second != 0) index = builder.create<arith::AddIOp>(op.getLoc(), position, integer(read->second));
                Value byte = builder.create<func::CallOp>(op.getLoc(), imports.readAt, ValueRange{buffer, index}).getResult(0);
                Value number = builder.create<arith::SIToFPOp>(op.getLoc(), builder.getF64Type(), byte);
                OperationState state(op.getLoc(), tsnet::NumberPackOp::getOperationName());
                state.addTypes(op.getResult(0).getType());
                state.addOperands({number, present});
                mapping.map(op.getResult(0), builder.create(state)->getResult(0));
            } else if (llvm::is_contained(window->receiverLoads, &op)) {
                mapping.map(op.getResult(0), receiver);
            } else builder.clone(op, mapping);
        } else if (auto read = dyn_cast<func::CallOp>(op); read && read.getCallee() == imports.index.getSymName()) {
            Value index = mapping.lookupOrDefault(definedIndex(read, imports));
            auto loaded = builder.create<func::CallOp>(op.getLoc(), imports.readByte, ValueRange{buffer, index});
            mapping.map(read.getResult(0), loaded.getResult(0));
        } else builder.clone(op, mapping);
    }

    tsnet::joinGuardedBlock(ordinary, fast, join, mapping, builder, location);
    // A fixed view still supports individual reads when the entire window
    // is out of bounds. Reuse the original probe for that path.
    if (keepNullableReads)
        versionReads(*ordinary, first, end, imports, nullptr, false, buffer);
}

bool windowOffset(Value value, const ByteWindow &window, int32_t &offset) {
    auto sameIndex = [&](Value base) {
        if (base == window.index) return true;
        auto select = base.getDefiningOp<arith::SelectOp>();
        FloatAttr missing;
        return select && select.getCondition() == window.present && select.getTrueValue() == window.index &&
            matchPattern(select.getFalseValue(), m_Constant(&missing)) && missing.getValue().isNaN();
    };
    offset = 0;
    if (sameIndex(value)) return true;
    auto add = value.getDefiningOp<arith::AddFOp>();
    auto sub = value.getDefiningOp<arith::SubFOp>();
    FloatAttr displacement;
    double delta;
    if (add && add.getFastmath() == arith::FastMathFlags::none &&
        ((sameIndex(add.getLhs()) && matchPattern(add.getRhs(), m_Constant(&displacement))) ||
         (sameIndex(add.getRhs()) && matchPattern(add.getLhs(), m_Constant(&displacement))))) {
        delta = displacement.getValueAsDouble();
    } else if (sub && sub.getFastmath() == arith::FastMathFlags::none &&
               sameIndex(sub.getLhs()) && matchPattern(sub.getRhs(), m_Constant(&displacement))) {
        delta = -displacement.getValueAsDouble();
    } else return false;
    if (delta < std::numeric_limits<int32_t>::min() || delta > std::numeric_limits<int32_t>::max() ||
        delta != std::trunc(delta)) return false;
    offset = static_cast<int32_t>(delta);
    return true;
}

void versionTypedReads(Block &block, func::CallOp first, func::CallOp last,
                       const ByteWindow &window, Imports &imports) {
    Block *ordinary = block.splitBlock(first->getIterator());
    Block *join = ordinary->splitBlock(std::next(last->getIterator()));
    OpBuilder builder(first.getContext());
    Block *fast = builder.createBlock(ordinary);
    Location location = first.getLoc();
    auto integer = [&](int32_t number) {
        return builder.create<arith::ConstantIntOp>(location, number, 32).getResult();
    };
    builder.setInsertionPointToEnd(&block);
    Value receiver = first.getOperand(0);
    Value position = builder.create<func::CallOp>(location, imports.typedWindow,
        ValueRange{receiver, window.index, integer(window.first), integer(window.last)}).getResult(0);
    Value valid = builder.create<arith::CmpIOp>(location, arith::CmpIPredicate::sge,
        position, integer(0));
    builder.create<cf::CondBranchOp>(location, valid, fast, ValueRange{}, ordinary, ValueRange{});

    builder.setInsertionPointToEnd(fast);
    IRMapping mapping;
    for (Operation &op : *ordinary) {
        auto read = llvm::find_if(window.reads, [&](auto item) { return item.first == &op; });
        if (read == window.reads.end()) {
            builder.clone(op, mapping);
            continue;
        }
        Value index = position;
        if (read->second != 0)
            index = builder.create<arith::AddIOp>(op.getLoc(), position, integer(read->second));
        Value byte = builder.create<func::CallOp>(op.getLoc(), imports.typedReadAt,
            ValueRange{receiver, index}).getResult(0);
        mapping.map(op.getResult(0), byte);
    }
    tsnet::joinGuardedBlock(ordinary, fast, join, mapping, builder, location);
}

bool findTypedByteWindow(Block &block, Imports &imports) {
    if (!imports.typedInt || !imports.typedWindow || !imports.typedReadAt) return false;
    if (auto *predecessor = block.getSinglePredecessor()) {
        auto branch = dyn_cast<cf::CondBranchOp>(predecessor->getTerminator());
        auto comparison = branch ? branch.getCondition().getDefiningOp<arith::CmpIOp>() : arith::CmpIOp{};
        auto guard = comparison ? comparison.getLhs().getDefiningOp<func::CallOp>() : func::CallOp{};
        if (guard && guard.getCallee() == imports.typedWindow.getSymName()) return false;
    }
    for (Operation &op : block) {
        auto first = dyn_cast<func::CallOp>(op);
        if (!first || first.getCallee() != imports.typedInt.getSymName() ||
            first->hasAttr("tsnet.skip_byte_window_guard")) continue;
        ByteWindow window{first.getOperand(1), {}};
        window.reads.emplace_back(&op, 0);
        func::CallOp last = first;
        unsigned remaining = 32;
        for (auto *next = op.getNextNode(); next && remaining-- != 0; next = next->getNextNode()) {
            auto call = dyn_cast<func::CallOp>(next);
            if (call && call.getCallee() == imports.typedInt.getSymName()) {
                int32_t offset;
                if (call->hasAttr("tsnet.skip_byte_window_guard") ||
                    call.getOperand(0) != first.getOperand(0) ||
                    !windowOffset(call.getOperand(1), window, offset)) break;
                window.first = std::min(window.first, offset);
                window.last = std::max(window.last, offset);
                window.reads.emplace_back(next, offset);
                last = call;
            } else if (!scalar(*next, imports)) break;
        }
        if (last != first) {
            versionTypedReads(block, first, last, window, imports);
            return true;
        }
    }
    return false;
}

bool findByteWindow(Block &block, Imports &imports) {
    if (!imports.windowPosition || !imports.readAt) return false;
    if (auto *predecessor = block.getSinglePredecessor()) {
        auto branch = dyn_cast<cf::CondBranchOp>(predecessor->getTerminator());
        auto condition = branch ? branch.getCondition().getDefiningOp<arith::CmpIOp>() : arith::CmpIOp{};
        auto probe = condition ? condition.getLhs().getDefiningOp<func::CallOp>() : func::CallOp{};
        if (probe && probe.getCallee() == imports.windowPosition.getSymName()) return false;
    }
    for (Operation &op : block) {
        auto first = dyn_cast<func::CallOp>(op);
        if (!first || first.getCallee() != imports.index.getSymName()) continue;
        auto pack = first.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
        if (!pack) continue;
        auto receiver = first.getOperand(0).getDefiningOp<func::CallOp>();
        bool frameRead = receiver && imports.frame && receiver.getCallee() == imports.frame.getSymName() &&
            matchPattern(receiver.getOperand(1), m_Constant()) && matchPattern(receiver.getOperand(2), m_Constant());
        if (!frameRead && !definedIndex(first, imports)) continue;
        ByteWindow window{pack->getOperand(0), pack->getOperand(1)};
        window.reads.emplace_back(&op, 0);
        Operation *last = first.getOperation(), *end = last;
        unsigned remaining = 32;
        for (auto *next = op.getNextNode(); next && remaining-- != 0; next = next->getNextNode()) {
            auto call = dyn_cast<func::CallOp>(next);
            if (frameRead && call && call.getCallee() == imports.frame.getSymName() &&
                llvm::equal(call.getOperands(), receiver.getOperands())) {
                window.receiverLoads.push_back(next);
            } else if (call && call.getCallee() == imports.index.getSymName()) {
                auto key = call.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
                IntegerAttr defined;
                int32_t offset;
                if (!key || (call.getOperand(0) != first.getOperand(0) &&
                             !llvm::is_contained(window.receiverLoads, call.getOperand(0).getDefiningOp())) ||
                    (key->getOperand(1) != window.present &&
                     !(matchPattern(key->getOperand(1), m_Constant(&defined)) && defined.getValue().isOne())) ||
                    !windowOffset(key->getOperand(0), window, offset)) break;
                window.first = std::min(window.first, offset);
                window.last = std::max(window.last, offset);
                window.reads.emplace_back(next, offset);
                last = end = next;
            } else if (scalar(*next, imports)) {
                if (next->getPrevNode() == end) end = next;
            } else if (!(frameRead && call && imports.frameNumber &&
                         call.getCallee() == imports.frameNumber.getSymName())) break;
        }
        if (last != first.getOperation()) {
            bool sameReceiver = llvm::none_of(window.receiverLoads,
                [&](Operation *load) { return load->isBeforeInBlock(last); });
            bool keepNullableReads = sameReceiver && llvm::all_of(window.reads, [&](auto read) {
                return bool(definedIndex(cast<func::CallOp>(read.first), imports));
            });
            if (sameReceiver && !keepNullableReads) continue;
            // Join after scalar users of the last read so the fast path
            // can consume its known-present byte before the paths merge.
            versionReads(block, first, sameReceiver ? end : last, imports, &window, keepNullableReads);
            return true;
        }
    }
    return false;
}

void findReads(Block &block, Imports &imports) {
    for (Operation &op : block) {
        auto first = dyn_cast<func::CallOp>(op);
        Value index = first ? definedIndex(first, imports) : Value{};
        if (!index) continue;
        Value base = indexBase(index);
        func::CallOp last = first;
        unsigned limit = 32;
        for (auto *next = op.getNextNode(); next && limit-- != 0; next = next->getNextNode()) {
            auto call = dyn_cast<func::CallOp>(next);
            Value key = call ? definedIndex(call, imports) : Value{};
            if (key && call.getOperand(0) == first.getOperand(0) && indexBase(key) == base) last = call;
            else if (!scalar(*next, imports)) break;
        }
        // A cached backing array cannot survive an unknown operation. The
        // fast path does not execute source code or change the fixed buffer.
        if (last != first) {
            versionReads(block, first, last, imports);
            return;
        }
    }
}

struct IntegerIndex {
    Value bits;
    bool unsignedIndex = false;
    int64_t displacement = 0;
};

IntegerIndex promotedIndex(Value index) {
    if (auto cast = index.getDefiningOp<arith::SIToFPOp>(); cast && cast.getIn().getType().isSignlessInteger(32))
        return {cast.getIn()};
    if (auto cast = index.getDefiningOp<arith::UIToFPOp>(); cast && cast.getIn().getType().isSignlessInteger(32))
        return {cast.getIn(), true};
    return {};
}

IntegerIndex displacedIndex(Value index) {
    if (auto direct = promotedIndex(index); direct.bits) return direct;
    FloatAttr displacement;
    IntegerIndex base;
    int direction = 1;
    if (auto add = index.getDefiningOp<arith::AddFOp>(); add && add.getFastmath() == arith::FastMathFlags::none) {
        if (matchPattern(add.getRhs(), m_Constant(&displacement))) base = promotedIndex(add.getLhs());
        else if (matchPattern(add.getLhs(), m_Constant(&displacement))) base = promotedIndex(add.getRhs());
    } else if (auto sub = index.getDefiningOp<arith::SubFOp>(); sub && sub.getFastmath() == arith::FastMathFlags::none &&
               matchPattern(sub.getRhs(), m_Constant(&displacement))) {
        base = promotedIndex(sub.getLhs());
        direction = -1;
    }
    if (!base.bits) return {};
    double delta = displacement.getValueAsDouble();
    if (!(delta >= std::numeric_limits<int32_t>::min() && delta <= std::numeric_limits<int32_t>::max()) ||
        delta != std::trunc(delta)) return {};
    // Both the promoted index and its sum with a signed i32 are exact in f64.
    base.displacement = direction * static_cast<int64_t>(delta);
    return base;
}

void lowerIntegerByteReads(ModuleOp module, SymbolTable &symbols, StringRef sourceName,
                           StringRef targetName, Type result) {
    auto *context = module.getContext();
    auto array = tsnet::Uint8ArrayType::get(context);
    auto i64 = IntegerType::get(context, 64);
    auto source = Imports::find(symbols, sourceName, {array, Float64Type::get(context)}, result);
    auto target = Imports::find(symbols, targetName, {array, i64}, result);
    if (!source || !target) return;
    for (auto function : module.getOps<func::FuncOp>())
        function.walk([&](func::CallOp call) {
            if (call.getCallee() != source.getSymName() ||
                call->getParentWithTrait<OpTrait::SymbolTable>() != module.getOperation()) return;
            IntegerIndex index = displacedIndex(call.getOperand(1));
            if (!index.bits) return;
            OpBuilder builder(call);
            const auto location = call.getLoc();
            Value wide;
            if (index.unsignedIndex) wide = builder.create<arith::ExtUIOp>(location, i64, index.bits);
            else wide = builder.create<arith::ExtSIOp>(location, i64, index.bits);
            if (index.displacement != 0) {
                auto amount = builder.create<arith::ConstantIntOp>(location, index.displacement, 64);
                wide = builder.create<arith::AddIOp>(location, wide, amount);
            }
            auto read = builder.create<func::CallOp>(location, target, ValueRange{call.getOperand(0), wide});
            call.getResult(0).replaceAllUsesWith(read.getResult(0));
            call.erase();
        });
}

struct GuardedByteReads final : PassWrapper<GuardedByteReads, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(GuardedByteReads)
    StringRef getArgument() const override { return "tsnet-guard-byte-reads"; }
    StringRef getDescription() const override { return "Share fixed byte-array checks across consecutive numeric reads"; }

    void runOnOperation() override {
        SymbolTable symbols(getOperation());
        auto *context = &getContext();
        auto value = tsnet::ValueType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto f64 = Float64Type::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto i1 = IntegerType::get(context, 1);
        lowerIntegerByteReads(getOperation(), symbols, "__tsnet_uint8_read", "__tsnet_uint8_read_index", number);
        lowerIntegerByteReads(getOperation(), symbols, "__tsnet_uint8_read_int", "__tsnet_uint8_read_int_index", i32);
        auto bytes = MemRefType::get({ShapedType::kDynamic}, IntegerType::get(context, 8));
        Imports imports{
            Imports::find(symbols, "__tsnet_index_get_number", {value, number}, number),
            Imports::find(symbols, "__tsnet_int32", {f64}, IntegerType::get(context, 32)),
            Imports::find(symbols, "__tsnet_probe_byte_read_buffer", {value}, bytes),
            Imports::find(symbols, "__tsnet_has_byte_read_buffer", {bytes}, IntegerType::get(context, 1)),
            Imports::find(symbols, "__tsnet_read_byte_number", {bytes, f64}, number),
            Imports::find(symbols, "__tsnet_frame_read_slot", {value, i32, i32}, value),
            Imports::find(symbols, "__tsnet_frame_read_number_slot", {value, i32, i32}, number),
            Imports::find(symbols, "__tsnet_byte_window_position", {bytes, f64, i1, i32, i32}, i32),
            Imports::find(symbols, "__tsnet_read_byte_at", {bytes, i32}, i32),
            Imports::find(symbols, "__tsnet_uint8_read_int", {tsnet::Uint8ArrayType::get(context), f64}, i32),
            Imports::find(symbols, "__tsnet_typed_byte_window_position",
                {tsnet::Uint8ArrayType::get(context), f64, i32, i32}, i32),
            Imports::find(symbols, "__tsnet_read_typed_byte_at", {tsnet::Uint8ArrayType::get(context), i32}, i32)
        };
        for (auto function : getOperation().getOps<func::FuncOp>()) {
            llvm::SmallVector<Block *> blocks;
            for (Block &block : function.getBody()) blocks.push_back(&block);
            for (Block *block : blocks) findTypedByteWindow(*block, imports);
        }
        getOperation().walk([](func::CallOp call) { call->removeAttr("tsnet.skip_byte_window_guard"); });
        if (!imports.index || !imports.toInt32 || !imports.probe || !imports.hasBuffer || !imports.readByte) return;
        for (auto function : getOperation().getOps<func::FuncOp>()) {
            llvm::SmallVector<Block *> blocks;
            for (Block &block : function.getBody()) blocks.push_back(&block);
            for (Block *block : blocks)
                if (!findByteWindow(*block, imports)) findReads(*block, imports);
        }
    }
};
}

void registerGuardedByteReads() { mlir::PassRegistration<GuardedByteReads>(); }

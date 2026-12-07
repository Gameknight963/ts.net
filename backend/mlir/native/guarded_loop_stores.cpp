#include "tsnet_dialect.h"
#include "mlir/Analysis/CFGLoopInfo.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/Dialect/MemRef/IR/MemRef.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/IRMapping.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallVector.h"

namespace {
using namespace mlir;

func::FuncOp external(ModuleOp module, StringRef name, TypeRange inputs, TypeRange results) {
    auto function = module.lookupSymbol<func::FuncOp>(name);
    return function && function.isExternal() && function.isPrivate() &&
        llvm::equal(function.getArgumentTypes(), inputs) && llvm::equal(function.getResultTypes(), results)
        ? function : func::FuncOp{};
}

struct StoreImports {
    func::FuncOp indexed, probe, hasBuffer, write, probePacked, hasPacked, canonicalNumber;
    func::FuncOp typedIndexed, probeDense;

    bool isTypedStore(func::CallOp call) {
        return typedIndexed && call.getCallee() == typedIndexed.getSymName();
    }
    bool isStore(func::CallOp call) {
        return isTypedStore(call) || (indexed && call.getCallee() == indexed.getSymName());
    }
};

bool constant(Value value, uint64_t expected) {
    IntegerAttr integer;
    return matchPattern(value, m_Constant(&integer)) && integer.getValue().getLimitedValue() == expected;
}

Value definedNumber(Value value) {
    auto pack = value.getDefiningOp<tsnet::NumberPackOp>();
    return pack && constant(pack->getOperand(1), 1) ? pack->getOperand(0) : Value{};
}

bool tryVersionStoreLoop(CFGLoop &loop, DominanceInfo &dominance, StoreImports &imports) {
    Block *header = loop.getHeader(), *preheader = loop.getLoopPredecessor();
    if (loop.getNumBlocks() != 2 || !preheader || header->getNumArguments() != 1) return false;
    auto entry = dyn_cast<cf::BranchOp>(preheader->getTerminator());
    Value index = header->getArgument(0);
    if (!entry || entry.getDest() != header || !index.getType().isInteger(32) ||
        entry.getDestOperands().size() != 1 || !constant(entry.getDestOperands().front(), 0)) return false;

    auto condition = dyn_cast<cf::CondBranchOp>(header->getTerminator());
    if (!condition || !condition.getTrueDestOperands().empty() || !condition.getFalseDestOperands().empty())
        return false;
    Block *body = condition.getTrueDest(), *exit = condition.getFalseDest();
    auto compare = condition.getCondition().getDefiningOp<arith::CmpIOp>();
    if (!loop.contains(body) || body == header || loop.contains(exit) || body->getNumArguments() != 0 ||
        !compare || &header->front() != compare.getOperation() || compare->getNextNode() != condition.getOperation() ||
        compare.getPredicate() != arith::CmpIPredicate::slt || compare.getLhs() != index ||
        !dominance.dominates(compare.getRhs(), entry)) return false;

    auto backedge = dyn_cast<cf::BranchOp>(body->getTerminator());
    if (!backedge || backedge.getDest() != header || backedge.getDestOperands().size() != 1) return false;
    auto increment = backedge.getDestOperands().front().getDefiningOp<arith::AddIOp>();
    if (!increment || increment->getBlock() != body ||
        !((increment.getLhs() == index && constant(increment.getRhs(), 1)) ||
          (increment.getRhs() == index && constant(increment.getLhs(), 1)))) return false;

    auto staysInLoop = [&loop](Value value) {
        return llvm::all_of(value.getUses(), [&loop](OpOperand &use) { return loop.contains(use.getOwner()->getBlock()); });
    };
    if (!staysInLoop(index) || !staysInLoop(compare.getResult())) return false;

    func::CallOp store;
    Value payload;
    unsigned operationCount = 0;
    for (Operation &op : *body) {
        if (++operationCount > 32 || !llvm::all_of(op.getResults(), staysInLoop)) return false;
        if (auto call = dyn_cast<func::CallOp>(op)) {
            if (store || !imports.isStore(call) ||
                !dominance.dominates(call.getOperand(0), entry)) return false;
            auto packedIndex = definedNumber(call.getOperand(1));
            auto conversion = packedIndex ? packedIndex.getDefiningOp<arith::SIToFPOp>() : arith::SIToFPOp{};
            payload = definedNumber(call.getOperand(2));
            if (!conversion || conversion.getIn() != index || !payload) return false;
            store = call;
        } else if (!isa<cf::BranchOp, arith::ConstantOp, arith::AddIOp, arith::SubIOp, arith::MulIOp,
                        arith::AddFOp, arith::SubFOp, arith::MulFOp, arith::DivFOp, arith::NegFOp,
                        arith::SIToFPOp, arith::UIToFPOp, arith::CmpIOp, arith::CmpFOp, arith::SelectOp,
                        arith::AndIOp, arith::OrIOp, arith::XOrIOp, tsnet::NumberPackOp,
                        tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op)) return false;
    }
    if (!store) return false;

    Location loc = store.getLoc();
    OpBuilder builder(entry);
    auto cloneStoreLoop = [&](Value buffer, bool packed) {
        OpBuilder::InsertionGuard restore(builder);
        Block *fastHeader = builder.createBlock(exit, {index.getType()}, {index.getLoc()});
        Block *fastBody = builder.createBlock(exit);
        IRMapping mapping;
        Value fastIndex = fastHeader->getArgument(0);
        mapping.map(index, fastIndex);
        mapping.map(header, fastHeader);

        builder.setInsertionPointToEnd(fastHeader);
        Value fastCondition = builder.clone(*compare, mapping)->getResult(0);
        builder.create<cf::CondBranchOp>(condition.getLoc(), fastCondition, fastBody, ValueRange{}, exit, ValueRange{});
        builder.setInsertionPointToEnd(fastBody);
        for (Operation &op : *body) {
            if (&op != store.getOperation()) {
                builder.clone(op, mapping);
                continue;
            }
            Value value = mapping.lookupOrDefault(payload);
            if (packed) {
                Value canonical = builder.create<func::CallOp>(loc, imports.canonicalNumber, ValueRange{value}).getResult(0);
                Value slot = builder.create<arith::IndexCastOp>(loc, builder.getIndexType(), fastIndex);
                builder.create<memref::StoreOp>(loc, canonical, buffer, ValueRange{slot});
            } else {
                builder.create<func::CallOp>(loc, imports.write, ValueRange{buffer, fastIndex, value});
            }
        }
        return fastHeader;
    };

    // The loop cannot execute source code or invalidate either backing store.
    if (imports.isTypedStore(store)) {
        Value buffer = builder.create<func::CallOp>(loc, imports.probeDense,
            ValueRange{store.getOperand(0), compare.getRhs()}).getResult(0);
        Value valid = builder.create<func::CallOp>(loc, imports.hasPacked, ValueRange{buffer}).getResult(0);
        Block *fastHeader = cloneStoreLoop(buffer, true);
        builder.create<cf::CondBranchOp>(entry.getLoc(), valid, fastHeader, entry.getDestOperands(),
                                       header, entry.getDestOperands());
        entry.erase();
        return true;
    }
    Value buffer = builder.create<func::CallOp>(loc, imports.probe,
        ValueRange{store.getOperand(0), compare.getRhs()}).getResult(0);
    Value valid = builder.create<func::CallOp>(loc, imports.hasBuffer, ValueRange{buffer}).getResult(0);
    Block *fastHeader = cloneStoreLoop(buffer, false);
    Block *fallback = header;
    ValueRange fallbackOperands = entry.getDestOperands();
    if (imports.probePacked && imports.hasPacked && imports.canonicalNumber) {
        fallback = builder.createBlock(exit);
        fallbackOperands = ValueRange{};
        Value packedBuffer = builder.create<func::CallOp>(loc, imports.probePacked,
            ValueRange{store.getOperand(0), compare.getRhs()}).getResult(0);
        Value packed = builder.create<func::CallOp>(loc, imports.hasPacked, ValueRange{packedBuffer}).getResult(0);
        Block *packedHeader = cloneStoreLoop(packedBuffer, true);
        builder.create<cf::CondBranchOp>(entry.getLoc(), packed, packedHeader, entry.getDestOperands(),
                                       header, entry.getDestOperands());
    }
    builder.setInsertionPoint(entry);
    builder.create<cf::CondBranchOp>(entry.getLoc(), valid, fastHeader, entry.getDestOperands(),
                                   fallback, fallbackOperands);
    entry.erase();
    return true;
}

void findStoreLoops(CFGLoop &loop, llvm::SmallVectorImpl<CFGLoop *> &leaves) {
    if (loop.isInnermost()) leaves.push_back(&loop);
    else for (CFGLoop *child : loop.getSubLoops()) findStoreLoops(*child, leaves);
}

struct GuardedLoopStores final : PassWrapper<GuardedLoopStores, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(GuardedLoopStores)
    StringRef getArgument() const override { return "tsnet-guard-loop-stores"; }
    StringRef getDescription() const override { return "Check array backing storage once before numeric store loops"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        auto value = tsnet::ValueType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto i1 = IntegerType::get(context, 1);
        auto f64 = Float64Type::get(context);
        auto bytes = MemRefType::get({ShapedType::kDynamic}, IntegerType::get(context, 8));
        auto doubles = MemRefType::get({ShapedType::kDynamic}, f64);
        StoreImports imports{
            external(module, "__tsnet_index_set_number_key", {value, number, number}, {}),
            external(module, "__tsnet_probe_int32_write_buffer", {value, i32}, {bytes}),
            external(module, "__tsnet_has_byte_read_buffer", {bytes}, {i1}),
            external(module, "__tsnet_write_int32_buffer", {bytes, i32, f64}, {}),
            external(module, "__tsnet_probe_packed_number_write", {value, i32}, {doubles}),
            external(module, "__tsnet_has_packed_number_buffer", {doubles}, {i1}),
            external(module, "__tsnet_canonical_number", {f64}, {f64}),
            external(module, "__tsnet_write_numeric_array", {tsnet::NumericArrayType::get(context), number, number}, {}),
            external(module, "__tsnet_probe_dense_numeric_write", {tsnet::NumericArrayType::get(context), i32}, {doubles})
        };
        if (!imports.probe || !imports.hasBuffer || !imports.write) imports.indexed = {};
        if (!imports.probeDense || !imports.hasPacked || !imports.canonicalNumber) imports.typedIndexed = {};
        if (!imports.indexed && !imports.typedIndexed) return;
        for (func::FuncOp function : module.getOps<func::FuncOp>()) {
            if (function.isExternal() || function.getBody().hasOneBlock()) continue;
            bool hasStore = false;
            function.walk([&](func::CallOp call) { hasStore |= imports.isStore(call); });
            if (!hasStore) continue;
            DominanceInfo dominance(function);
            CFGLoopInfo loops(dominance.getDomTree(&function.getBody()));
            llvm::SmallVector<CFGLoop *> leaves;
            for (CFGLoop *loop : loops) findStoreLoops(*loop, leaves);
            for (CFGLoop *loop : leaves)
                if (tryVersionStoreLoop(*loop, dominance, imports)) break;
        }
    }
};
} // namespace

void registerGuardedLoopStores() { mlir::PassRegistration<GuardedLoopStores>(); }

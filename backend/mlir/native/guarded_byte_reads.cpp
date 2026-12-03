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
#include <iterator>

namespace {
using namespace mlir;

struct Imports {
    func::FuncOp index, toInt32, probe, hasBuffer, readByte;

    static func::FuncOp find(SymbolTable &symbols, StringRef name, TypeRange arguments, Type result) {
        auto function = symbols.lookup<func::FuncOp>(name);
        return function && function.isExternal() && function.isPrivate() &&
            llvm::equal(function.getArgumentTypes(), arguments) && function.getNumResults() == 1 &&
            function.getResultTypes().front() == result
            ? function : func::FuncOp{};
    }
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
    if (auto call = dyn_cast<func::CallOp>(op)) return call.getCallee() == imports.toInt32.getSymName();
    return isa<arith::ConstantOp, arith::SelectOp, arith::AddFOp, arith::SubFOp, arith::MulFOp,
               arith::AddIOp, arith::SubIOp, arith::CmpIOp, arith::CmpFOp, arith::SIToFPOp,
               arith::AndIOp, arith::OrIOp, arith::XOrIOp, arith::ShLIOp, arith::ShRSIOp, arith::ShRUIOp,
               tsnet::NumberPackOp, tsnet::NumberDefinedOp, tsnet::NumberPayloadOp>(op);
}

void versionReads(Block &block, func::CallOp first, func::CallOp last, Imports &imports) {
    Block *ordinary = block.splitBlock(first->getIterator());
    Block *join = ordinary->splitBlock(std::next(last->getIterator()));
    OpBuilder builder(first.getContext());
    Block *fast = builder.createBlock(ordinary);
    Location location = first.getLoc();
    builder.setInsertionPointToEnd(&block);
    Value receiver = first.getOperand(0);
    Value buffer = builder.create<func::CallOp>(location, imports.probe, ValueRange{receiver}).getResult(0);
    Value valid = builder.create<func::CallOp>(location, imports.hasBuffer, ValueRange{buffer}).getResult(0);
    builder.create<cf::CondBranchOp>(location, valid, fast, ValueRange{}, ordinary, ValueRange{});

    builder.setInsertionPointToEnd(fast);
    IRMapping mapping;
    for (Operation &op : *ordinary) {
        if (auto read = dyn_cast<func::CallOp>(op); read && read.getCallee() == imports.index.getSymName()) {
            Value index = mapping.lookupOrDefault(definedIndex(read, imports));
            auto loaded = builder.create<func::CallOp>(op.getLoc(), imports.readByte, ValueRange{buffer, index});
            mapping.map(read.getResult(0), loaded.getResult(0));
        } else builder.clone(op, mapping);
    }

    llvm::SmallVector<Value> ordinaryResults, fastResults;
    for (Operation &op : *ordinary) {
        for (Value result : op.getResults()) {
            auto escapes = [ordinary](OpOperand &use) { return use.getOwner()->getBlock() != ordinary; };
            if (!llvm::any_of(result.getUses(), escapes)) continue;
            Value merged = join->addArgument(result.getType(), result.getLoc());
            result.replaceUsesWithIf(merged, escapes);
            ordinaryResults.push_back(result);
            fastResults.push_back(mapping.lookup(result));
        }
    }
    builder.create<cf::BranchOp>(location, join, fastResults);
    builder.setInsertionPointToEnd(ordinary);
    builder.create<cf::BranchOp>(location, join, ordinaryResults);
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
        auto bytes = MemRefType::get({ShapedType::kDynamic}, IntegerType::get(context, 8));
        Imports imports{
            Imports::find(symbols, "__tsnet_index_get_number", {value, number}, number),
            Imports::find(symbols, "__tsnet_int32", {f64}, IntegerType::get(context, 32)),
            Imports::find(symbols, "__tsnet_probe_byte_read_buffer", {value}, bytes),
            Imports::find(symbols, "__tsnet_has_byte_read_buffer", {bytes}, IntegerType::get(context, 1)),
            Imports::find(symbols, "__tsnet_read_byte_number", {bytes, f64}, number)
        };
        if (!imports.index || !imports.toInt32 || !imports.probe || !imports.hasBuffer || !imports.readByte) return;
        for (auto function : getOperation().getOps<func::FuncOp>()) {
            llvm::SmallVector<Block *> blocks;
            for (Block &block : function.getBody()) blocks.push_back(&block);
            for (Block *block : blocks) findReads(*block, imports);
        }
    }
};
}

void registerGuardedByteReads() { mlir::PassRegistration<GuardedByteReads>(); }

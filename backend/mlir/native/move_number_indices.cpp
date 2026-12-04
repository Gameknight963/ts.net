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
#include "llvm/ADT/SmallVector.h"
#include <iterator>

namespace {
using namespace mlir;

struct IndexMove {
    func::CallOp read, writeTarget, writeSource;
    SmallVector<Value, 5> inputs;
};

Value signedNumber(Value value) {
    auto pack = value.getDefiningOp<tsnet::NumberPackOp>();
    IntegerAttr present;
    if (!pack || !matchPattern(pack->getOperand(1), m_Constant(&present)) || !present.getValue().isOne())
        return {};
    auto promote = pack->getOperand(0).getDefiningOp<arith::SIToFPOp>();
    return promote && promote.getIn().getType().isSignlessInteger(32) ? promote.getIn() : Value{};
}

IndexMove matchMove(func::CallOp read, func::FuncOp write) {
    IndexMove move{read};
    unsigned remaining = 12;
    for (auto *operation = read->getNextNode(); operation && remaining != 0; operation = operation->getNextNode(), --remaining) {
        if (auto call = dyn_cast<func::CallOp>(operation)) {
            if (call.getCallee() != write.getSymName()) return {};
            if (!move.writeTarget) {
                if (call.getOperand(2) != read.getResult(0)) return {};
                move.writeTarget = call;
            } else {
                if (call.getOperand(0) != read.getOperand(0) || call.getOperand(1) != read.getOperand(1))
                    return {};
                move.writeSource = call;
                break;
            }
        } else if (!isa<arith::ConstantOp, arith::SIToFPOp, tsnet::NumberPackOp,
                        tsnet::NumberDefinedOp, tsnet::NumberPayloadOp>(operation)) return {};
    }
    if (!move.writeSource) return {};
    move.inputs = {read.getOperand(0), signedNumber(read.getOperand(1)), move.writeTarget.getOperand(0),
        signedNumber(move.writeTarget.getOperand(1)), signedNumber(move.writeSource.getOperand(2))};
    for (Value input : move.inputs) {
        if (!input) return {};
        auto *definition = input.getDefiningOp();
        // An operand in another block already dominates every matched use.
        if (definition && definition->getBlock() == read->getBlock() && !definition->isBeforeInBlock(read))
            return {};
    }
    return move;
}

void emitMove(IndexMove &move, func::FuncOp helper) {
    Block *entry = move.read->getBlock();
    Block *ordinary = entry->splitBlock(move.read->getIterator());
    Block *join = ordinary->splitBlock(std::next(move.writeSource->getIterator()));
    OpBuilder builder(move.read.getContext());
    Block *fast = builder.createBlock(ordinary);
    Location loc = move.read.getLoc();
    builder.setInsertionPointToEnd(entry);
    Value previous = builder.create<func::CallOp>(loc, helper, move.inputs).getResult(0);
    OperationState defined(loc, tsnet::NumberDefinedOp::getOperationName());
    defined.addOperands(previous);
    defined.addTypes(builder.getI1Type());
    Value succeeded = builder.create(defined)->getResult(0);
    builder.create<cf::CondBranchOp>(loc, succeeded, fast, ValueRange{}, ordinary, ValueRange{});

    builder.setInsertionPointToEnd(fast);
    IRMapping mapping;
    mapping.map(move.read.getResult(0), previous);
    for (Operation &operation : *ordinary)
        if (!isa<func::CallOp>(operation)) builder.clone(operation, mapping);
    tsnet::joinGuardedBlock(ordinary, fast, join, mapping, builder, loc);
}

struct MoveNumberIndices final : PassWrapper<MoveNumberIndices, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(MoveNumberIndices)
    StringRef getArgument() const override { return "tsnet-move-number-indices"; }
    StringRef getDescription() const override { return "Combine a guarded numeric index move and replacement"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        Type value = tsnet::ValueType::get(context), number = tsnet::NumberType::get(context);
        Type i32 = IntegerType::get(context, 32);
        auto external = [&](StringRef name, TypeRange inputs, TypeRange outputs) -> func::FuncOp {
            auto function = module.lookupSymbol<func::FuncOp>(name);
            return function && function.isExternal() && function.isPrivate() &&
                function.getFunctionType() == FunctionType::get(context, inputs, outputs) ? function : func::FuncOp{};
        };
        auto read = external("__tsnet_index_get_number", {value, number}, {number});
        auto write = external("__tsnet_index_set_number_key", {value, number, number}, {});
        auto helper = external("__tsnet_try_move_number_index", {value, i32, value, i32, i32}, {number});
        if (!read || !write || !helper) return;

        for (auto function : module.getOps<func::FuncOp>()) {
            IndexMove move;
            for (Block &block : function.getBody()) {
                for (auto call : block.getOps<func::CallOp>()) {
                    if (call.getCallee() != read.getSymName()) continue;
                    move = matchMove(call, write);
                    if (move.writeSource) break;
                }
                if (move.writeSource) break;
            }
            if (move.writeSource) emitMove(move, helper);
        }
    }
};
} // namespace

void registerMoveNumberIndices() { mlir::PassRegistration<MoveNumberIndices>(); }

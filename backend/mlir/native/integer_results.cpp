#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/ADT/StringMap.h"

namespace {
using namespace mlir;

Value definedInteger(func::ReturnOp result) {
    auto pack = result.getOperand(0).getDefiningOp<tsnet::NumberPackOp>();
    IntegerAttr present;
    if (!pack || !matchPattern(pack->getOperand(1), m_Constant(&present)) || !present.getValue().isOne())
        return {};
    auto promote = pack->getOperand(0).getDefiningOp<arith::SIToFPOp>();
    if (!promote || !promote.getIn().getType().isSignlessInteger(32)) return {};
    // A function already forwarding an integer result needs no second wrapper.
    if (promote.getIn().getDefiningOp<func::CallOp>()) return {};
    return promote.getIn();
}

Value packNumber(OpBuilder &builder, Location loc, Value integer, Type number) {
    Value payload = builder.create<arith::SIToFPOp>(loc, builder.getF64Type(), integer);
    Value present = builder.create<arith::ConstantIntOp>(loc, 1, 1);
    OperationState pack(loc, tsnet::NumberPackOp::getOperationName());
    pack.addTypes(number);
    pack.addOperands({payload, present});
    return builder.create(pack)->getResult(0);
}

void specialize(func::FuncOp function, ArrayRef<func::CallOp> calls, SymbolTable &symbols) {
    Type number = tsnet::NumberType::get(function.getContext());
    if (function.getNumResults() != 1 || function.getResultTypes().front() != number ||
        !llvm::all_of(function->getAttrs(), [](NamedAttribute attribute) {
            StringRef name = attribute.getName().getValue();
            return name == "sym_name" || name == "sym_visibility" || name == "function_type";
        })) return;
    for (auto call : calls)
        if (call->getParentOfType<func::FuncOp>() == function) return;

    llvm::SmallVector<std::pair<func::ReturnOp, Value>> returns;
    for (Block &block : function.getBody()) {
        for (Operation &op : block)
            if (op.getNumRegions() != 0) return;
        if (auto result = dyn_cast<func::ReturnOp>(block.getTerminator())) {
            Value integer = definedInteger(result);
            if (!integer) return;
            returns.emplace_back(result, integer);
        }
    }
    if (returns.empty()) return;

    // The original entry is still referenced by function values and adapters.
    // Only a resolved direct call uses the integer calling convention.
    OpBuilder builder(function);
    Location loc = function.getLoc();
    auto type = builder.getFunctionType(function.getArgumentTypes(), {builder.getI32Type()});
    auto worker = func::FuncOp::create(loc, (function.getSymName() + "_i32").str(), type);
    SymbolTable::setSymbolVisibility(worker, SymbolTable::Visibility::Private);
    symbols.insert(worker);
    worker.getBody().takeBody(function.getBody());
    for (auto [result, integer] : returns) result->setOperands(integer);

    auto *entry = function.addEntryBlock();
    builder.setInsertionPointToStart(entry);
    Value wrapped = builder.create<func::CallOp>(loc, worker, entry->getArguments()).getResult(0);
    builder.create<func::ReturnOp>(loc, packNumber(builder, loc, wrapped, number));

    for (auto call : calls) {
        builder.setInsertionPoint(call);
        Location callLocation = call.getLoc();
        Value integer = builder.create<func::CallOp>(callLocation, worker, call.getOperands()).getResult(0);
        call.getResult(0).replaceAllUsesWith(packNumber(builder, callLocation, integer, number));
        call.erase();
    }
}

struct IntegerResults final : PassWrapper<IntegerResults, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(IntegerResults)
    StringRef getArgument() const override { return "tsnet-integer-results"; }
    StringRef getDescription() const override { return "Keep proven integer results across direct calls"; }

    void runOnOperation() override {
        auto module = getOperation();
        SymbolTable symbols(module);
        llvm::SmallVector<func::FuncOp> functions;
        llvm::StringMap<llvm::SmallVector<func::CallOp, 4>> calls;
        for (auto function : module.getOps<func::FuncOp>()) {
            if (function.isExternal()) continue;
            functions.push_back(function);
            function.walk([&](func::CallOp call) {
                if (call->getParentWithTrait<OpTrait::SymbolTable>() == module.getOperation())
                    calls[call.getCallee()].push_back(call);
            });
        }
        for (auto function : functions)
            if (auto found = calls.find(function.getSymName()); found != calls.end())
                specialize(function, found->getValue(), symbols);
    }
};
} // namespace

void registerIntegerResults() { mlir::PassRegistration<IntegerResults>(); }

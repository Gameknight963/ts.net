#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/IRMapping.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "llvm/ADT/BitVector.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/ADT/StringMap.h"

namespace {
using namespace mlir;

Value presentPayload(Value number) {
    auto pack = number.getDefiningOp<tsnet::NumberPackOp>();
    IntegerAttr present;
    if (!pack || !matchPattern(pack->getOperand(1), m_Constant(&present)) || !present.getValue().isOne())
        return {};
    return pack->getOperand(0);
}

Value definedInteger(func::ReturnOp result) {
    Value payload = presentPayload(result.getOperand(0));
    if (!payload) return {};
    auto promote = payload.getDefiningOp<arith::SIToFPOp>();
    if (!promote || !promote.getIn().getType().isSignlessInteger(32)) return {};
    // A function already forwarding an integer result needs no second wrapper.
    if (promote.getIn().getDefiningOp<func::CallOp>()) return {};
    return promote.getIn();
}

Value packNumber(OpBuilder &builder, Location loc, Value payload, Type number) {
    Value present = builder.create<arith::ConstantIntOp>(loc, 1, 1);
    OperationState pack(loc, tsnet::NumberPackOp::getOperationName());
    pack.addTypes(number);
    pack.addOperands({payload, present});
    return builder.create(pack)->getResult(0);
}

bool specializeInteger(func::FuncOp function, ArrayRef<func::CallOp> calls,
                       ArrayRef<func::ReturnOp> exits, SymbolTable &symbols, Type number) {
    llvm::SmallVector<std::pair<func::ReturnOp, Value>> returns;
    for (auto result : exits) {
        Value integer = definedInteger(result);
        if (!integer) return false;
        returns.emplace_back(result, integer);
    }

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
    Value payload = builder.create<arith::SIToFPOp>(loc, builder.getF64Type(), wrapped);
    builder.create<func::ReturnOp>(loc, packNumber(builder, loc, payload, number));

    for (auto call : calls) {
        builder.setInsertionPoint(call);
        Location callLocation = call.getLoc();
        Value integer = builder.create<func::CallOp>(callLocation, worker, call.getOperands()).getResult(0);
        Value value = builder.create<arith::SIToFPOp>(callLocation, builder.getF64Type(), integer);
        call.getResult(0).replaceAllUsesWith(packNumber(builder, callLocation, value, number));
        call.erase();
    }
    return true;
}

void specializeDouble(func::FuncOp function, ArrayRef<func::CallOp> calls,
                      ArrayRef<func::ReturnOp> exits, SymbolTable &symbols, Type number) {
    OpBuilder builder(function);
    auto f64 = builder.getF64Type();
    Block &entry = function.getBody().front();
    llvm::SmallVector<Type> inputs;
    llvm::BitVector unusedInputs(entry.getNumArguments());
    llvm::SmallVector<unsigned> numericInputs;
    for (auto [index, argument] : llvm::enumerate(entry.getArguments())) {
        Type type = argument.getType();
        if (argument.use_empty()) {
            unusedInputs.set(index);
            continue;
        }
        if (type == number) {
            numericInputs.push_back(index);
            type = f64;
        }
        inputs.push_back(type);
    }
    if (numericInputs.empty()) return;

    for (auto result : exits) {
        Value value = result.getOperand(0);
        auto argument = dyn_cast<BlockArgument>(value);
        if (!(argument && argument.getOwner() == &entry) && !presentPayload(value)) return;
    }

    struct DirectCall {
        func::CallOp call;
        llvm::SmallVector<Value> arguments;
    };
    llvm::SmallVector<DirectCall> direct;
    for (auto call : calls) {
        if (!llvm::all_of(numericInputs, [&](unsigned index) { return bool(presentPayload(call.getOperand(index))); }))
            continue;
        DirectCall site{call, {}};
        for (auto [index, argument] : llvm::enumerate(call.getOperands())) {
            if (unusedInputs.test(index)) continue;
            site.arguments.push_back(argument.getType() == number ? presentPayload(argument) : argument);
        }
        direct.push_back(std::move(site));
    }
    if (direct.empty()) return;

    // Keep the original body for callable adapters and possibly missing
    // arguments. Clone it once for direct calls with all numbers present.
    auto worker = func::FuncOp::create(function.getLoc(), (function.getSymName() + "_f64").str(),
        builder.getFunctionType(inputs, {f64}));
    SymbolTable::setSymbolVisibility(worker, SymbolTable::Visibility::Private);
    symbols.insert(worker);
    IRMapping mapping;
    function.getBody().cloneInto(&worker.getBody(), mapping);
    builder.setInsertionPointToStart(&worker.getBody().front());
    for (unsigned index : numericInputs) {
        auto argument = worker.getArgument(index);
        argument.setType(f64);
        Value packed = packNumber(builder, argument.getLoc(), argument, number);
        argument.replaceAllUsesExcept(packed, packed.getDefiningOp());
    }
    for (auto result : exits) {
        auto cloned = cast<func::ReturnOp>(mapping.lookup(result.getOperation()));
        cloned->setOperands(presentPayload(cloned.getOperand(0)));
    }
    worker.getBody().front().eraseArguments(unusedInputs);
    for (auto &site : direct) {
        builder.setInsertionPoint(site.call);
        Location loc = site.call.getLoc();
        Value value = builder.create<func::CallOp>(loc, worker, site.arguments).getResult(0);
        site.call.getResult(0).replaceAllUsesWith(packNumber(builder, loc, value, number));
        site.call.erase();
    }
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

    llvm::SmallVector<func::ReturnOp> exits;
    for (Block &block : function.getBody()) {
        for (Operation &op : block)
            if (op.getNumRegions() != 0) return;
        if (auto result = dyn_cast<func::ReturnOp>(block.getTerminator()))
            exits.push_back(result);
    }
    if (exits.empty()) return;
    if (!specializeInteger(function, calls, exits, symbols, number))
        specializeDouble(function, calls, exits, symbols, number);
}

struct IntegerResults final : PassWrapper<IntegerResults, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(IntegerResults)
    StringRef getArgument() const override { return "tsnet-integer-results"; }
    StringRef getDescription() const override { return "Keep proven numeric values unwrapped across direct calls"; }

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

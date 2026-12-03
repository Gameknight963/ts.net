#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallVector.h"

namespace {
using namespace mlir;

constexpr llvm::StringLiteral readIndex = "__tsnet_index_get_number";
constexpr llvm::StringLiteral writeIndex = "__tsnet_index_set_number_key";
constexpr llvm::StringLiteral incrementIndex = "__tsnet_increment_number_index";

bool isFloatBits(Value value, uint64_t bits) {
    FloatAttr constant;
    return matchPattern(value, m_Constant(&constant)) &&
        constant.getValue().bitcastToAPInt().getZExtValue() == bits;
}

void combineIncrement(func::CallOp write, func::FuncOp target) {
    Value packed = write.getOperand(2);
    auto pack = packed.getDefiningOp<tsnet::NumberPackOp>();
    IntegerAttr present;
    if (!pack || !packed.hasOneUse() ||
        !matchPattern(pack->getOperand(1), m_Constant(&present)) || !present.getValue().isOne()) return;
    auto add = pack->getOperand(0).getDefiningOp<arith::AddFOp>();
    if (!add || !add.getResult().hasOneUse() || !isFloatBits(add.getRhs(), 0x3ff0000000000000)) return;
    auto number = add.getLhs().getDefiningOp<arith::SelectOp>();
    if (!number || !number.getResult().hasOneUse() || !isFloatBits(number.getFalseValue(), 0xfff8000000000000)) return;
    auto payload = number.getTrueValue().getDefiningOp<tsnet::NumberPayloadOp>();
    auto defined = number.getCondition().getDefiningOp<tsnet::NumberDefinedOp>();
    if (!payload || !defined || !number.getTrueValue().hasOneUse() || !number.getCondition().hasOneUse() ||
        payload->getOperand(0) != defined->getOperand(0)) return;
    auto read = payload->getOperand(0).getDefiningOp<func::CallOp>();
    if (!read || read.getCallee() != readIndex ||
        read.getOperand(0) != write.getOperand(0) || read.getOperand(1) != write.getOperand(1) ||
        read.getLoc() != write.getLoc() || read->getBlock() != write->getBlock() ||
        !read->isBeforeInBlock(write)) return;
    if (!llvm::all_of(read.getResult(0).getUsers(), [&](Operation *user) {
            return user == payload.getOperation() || user == defined.getOperation();
        })) return;

    Operation *chain[] = {payload.getOperation(), defined.getOperation(), number.getOperation(),
                          add.getOperation(), pack.getOperation()};
    for (auto *op : chain)
        if (op->getBlock() != write->getBlock()) return;
    for (auto *op = read->getNextNode(); op != write.getOperation(); op = op->getNextNode())
        if (!llvm::is_contained(chain, op) && !isa<arith::ConstantOp>(op)) return;

    // Preserve the original receiver/key and source point for both accesses.
    OpBuilder builder(write);
    builder.create<func::CallOp>(write.getLoc(), target, write.getOperands().take_front(2));
    write.erase();
    pack.erase();
    add.erase();
    number.erase();
    defined.erase();
    payload.erase();
    read.erase();
}

struct IncrementNumberIndices final : PassWrapper<IncrementNumberIndices, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(IncrementNumberIndices)
    StringRef getArgument() const override { return "tsnet-increment-number-indices"; }
    StringRef getDescription() const override { return "Combine unused numeric index increments"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        Type value = tsnet::ValueType::get(context), number = tsnet::NumberType::get(context);
        auto external = [&](StringRef name, TypeRange inputs, TypeRange outputs) -> func::FuncOp {
            auto function = module.lookupSymbol<func::FuncOp>(name);
            if (!function || !function.isExternal() ||
                function.getFunctionType() != FunctionType::get(context, inputs, outputs)) return {};
            return function;
        };
        auto target = external(incrementIndex, {value, number}, {});
        if (!target || !external(readIndex, {value, number}, {number}) ||
            !external(writeIndex, {value, number, number}, {})) return;

        llvm::SmallVector<func::CallOp> writes;
        module.walk([&](func::CallOp call) {
            if (call.getCallee() == writeIndex &&
                call->getParentWithTrait<OpTrait::SymbolTable>() == module.getOperation())
                writes.push_back(call);
        });
        for (auto write : writes) combineIncrement(write, target);
    }
};
} // namespace

void registerIncrementNumberIndices() { mlir::PassRegistration<IncrementNumberIndices>(); }

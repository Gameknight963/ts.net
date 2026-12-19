#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"

namespace {
using namespace mlir;

bool intrinsic(func::CallOp call, StringRef name, FunctionType type) {
    if (!call || call.getCallee() != name) return false;
    auto function = SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(call, call.getCalleeAttr());
    return function && function.isPrivate() && function.isExternal() &&
           function.getFunctionType() == type;
}

struct NarrowCharacterIndices final : PassWrapper<NarrowCharacterIndices, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NarrowCharacterIndices)
    NarrowCharacterIndices() = default;
    NarrowCharacterIndices(const NarrowCharacterIndices &other) : PassWrapper(other) {}
    StringRef getArgument() const override { return "tsnet-narrow-character-indices"; }
    StringRef getDescription() const override {
        return "Use integer array indices for proved UTF-16 character codes";
    }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        auto array = tsnet::Uint32ArrayType::get(context);
        auto string = tsnet::StringType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto f64 = Float64Type::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto boundedDouble = FunctionType::get(context, {string, f64}, {f64});
        auto boundedInteger = FunctionType::get(context, {string, i32}, {f64});

        struct Replacement {
            StringRef source;
            StringRef target;
            FunctionType before;
            FunctionType after;
        };
        Replacement replacements[] = {
            {"__tsnet_read_uint32_array", "__tsnet_read_uint32_array_at",
             FunctionType::get(context, {array, f64}, {number}),
             FunctionType::get(context, {array, i32}, {number})},
            {"__tsnet_read_uint32_bits", "__tsnet_read_uint32_bits_at",
             FunctionType::get(context, {array, f64}, {i32}),
             FunctionType::get(context, {array, i32}, {i32})},
            {"__tsnet_write_uint32_array", "__tsnet_write_uint32_array_at",
             FunctionType::get(context, {array, f64, f64}, {}),
             FunctionType::get(context, {array, i32, f64}, {})},
            {"__tsnet_write_uint32_bits", "__tsnet_write_uint32_bits_at",
             FunctionType::get(context, {array, f64, i32}, {}),
             FunctionType::get(context, {array, i32, i32}, {})},
        };

        SmallVector<std::pair<func::CallOp, func::FuncOp>> calls;
        module.walk([&](func::CallOp call) {
            if (call.getNumOperands() < 2 || call.getOperand(1).getType() != f64) return;
            auto key = call.getOperand(1).getDefiningOp<func::CallOp>();
            if (!intrinsic(key, "__tsnet_read_char_code_at_bounded", boundedDouble) &&
                !intrinsic(key, "__tsnet_read_char_code_at_bounded_int", boundedInteger)) return;
            for (auto replacement : replacements) {
                if (!intrinsic(call, replacement.source, replacement.before)) continue;
                auto target = module.lookupSymbol<func::FuncOp>(replacement.target);
                if (target && target.isPrivate() && target.isExternal() &&
                    target.getFunctionType() == replacement.after)
                    calls.emplace_back(call, target);
                break;
            }
        });

        for (auto [call, target] : calls) {
            OpBuilder builder(call);
            auto index = builder.create<arith::FPToSIOp>(call.getLoc(), i32, call.getOperand(1));
            SmallVector<Value> operands(call.getOperands());
            operands[1] = index;
            auto direct = builder.create<func::CallOp>(call.getLoc(), target, operands);
            if (call.getNumResults() == 1)
                call.getResult(0).replaceAllUsesWith(direct.getResult(0));
            call.erase();
        }
    }
};
}

void registerNarrowCharacterIndices() { mlir::PassRegistration<NarrowCharacterIndices>(); }

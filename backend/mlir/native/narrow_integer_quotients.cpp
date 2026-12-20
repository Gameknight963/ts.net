#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include <cmath>
#include <cstdint>

namespace {
using namespace mlir;

// Every i32 is exact in f64. Dividing it by 2^k is also exact, and
// ToInt32 truncates the quotient toward zero. Keep the ordinary path for
// values that have not already been proved to be integers.
struct NarrowIntegerQuotients final
    : PassWrapper<NarrowIntegerQuotients, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NarrowIntegerQuotients)
    NarrowIntegerQuotients() = default;
    NarrowIntegerQuotients(const NarrowIntegerQuotients &other) : PassWrapper(other) {}
    Option<bool> trustedBinding{*this, "trusted-binding",
        llvm::cl::desc("Use the built-in ToInt32 semantics"), llvm::cl::init(false)};
    StringRef getArgument() const override { return "tsnet-narrow-integer-quotients"; }
    StringRef getDescription() const override {
        return "Use integer division for exact integer quotients converted to int32";
    }

    void runOnOperation() override {
        if (!trustedBinding) return;
        auto module = getOperation();
        auto *context = &getContext();
        auto f64 = Float64Type::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto type = FunctionType::get(context, {f64}, {i32});
        SmallVector<func::CallOp> calls;
        module.walk([&](func::CallOp call) {
            if (call.getCallee() != "__tsnet_int32" ||
                call.getNumOperands() != 1 || call.getNumResults() != 1) return;
            auto target = SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(
                call, call.getCalleeAttr());
            if (!target || !target.isPrivate() || !target.isExternal() ||
                target.getFunctionType() != type) return;
            calls.push_back(call);
        });

        for (auto call : calls) {
            auto divide = call.getOperand(0).getDefiningOp<arith::DivFOp>();
            if (!divide) continue;
            auto signedInput = divide.getLhs().getDefiningOp<arith::SIToFPOp>();
            auto unsignedInput = divide.getLhs().getDefiningOp<arith::UIToFPOp>();
            bool isSigned = bool(signedInput);
            Value integer = isSigned ? signedInput.getIn()
                                     : unsignedInput ? unsignedInput.getIn() : Value{};
            if (!integer || integer.getType() != i32) continue;
            FloatAttr constant;
            if (!matchPattern(divide.getRhs(), m_Constant(&constant)) ||
                constant.getType() != f64) continue;
            double divisor = constant.getValue().convertToDouble();
            if (!std::isfinite(divisor) || divisor < 1) continue;
            int exponent = 0;
            if (std::frexp(divisor, &exponent) != 0.5 ||
                exponent > (isSigned ? 31 : 32)) continue;
            int64_t power = int64_t{1} << (exponent - 1);

            OpBuilder builder(call);
            Value right = builder.create<arith::ConstantIntOp>(call.getLoc(), power, 32);
            Value quotient = isSigned
                ? builder.create<arith::DivSIOp>(call.getLoc(), integer, right).getResult()
                : builder.create<arith::DivUIOp>(call.getLoc(), integer, right).getResult();
            call.getResult(0).replaceAllUsesWith(quotient);
            call.erase();
        }
    }
};
}

void registerNarrowIntegerQuotients() {
    mlir::PassRegistration<NarrowIntegerQuotients>();
}

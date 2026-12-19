#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"

namespace {
using namespace mlir;

bool intrinsic(func::CallOp call, StringRef name, FunctionType type) {
    if (!call || call.getCallee() != name) return false;
    auto function = SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(call, call.getCalleeAttr());
    return function && function.isPrivate() && function.isExternal() && function.getFunctionType() == type;
}

struct BitwiseRead {
    func::CallOp read;
    func::FuncOp bits;
    tsnet::NumberPayloadOp payload;
    tsnet::NumberDefinedOp defined;
    arith::SelectOp select;
    SmallVector<func::CallOp> conversions;
};

struct FoldUint32BitwiseReads final : PassWrapper<FoldUint32BitwiseReads, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(FoldUint32BitwiseReads)
    FoldUint32BitwiseReads() = default;
    FoldUint32BitwiseReads(const FoldUint32BitwiseReads &other) : PassWrapper(other) {}
    Option<bool> trustedBindings{*this, "trusted-bindings",
        llvm::cl::desc("Use the built-in Uint32Array read and ToInt32 semantics"), llvm::cl::init(false)};
    Option<bool> trustedNumericBindings{*this, "trusted-numeric-bindings",
        llvm::cl::desc("Use the built-in number array read and ToInt32 semantics"), llvm::cl::init(false)};
    StringRef getArgument() const override { return "tsnet-fold-uint32-bitwise-reads"; }
    StringRef getDescription() const override {
        return "Keep typed array reads as integer bits when only bitwise results are observed";
    }

    void runOnOperation() override {
        if (!trustedBindings && !trustedNumericBindings) return;
        auto module = getOperation();
        auto *context = &getContext();
        auto array = tsnet::Uint32ArrayType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto numericArray = tsnet::NumericArrayType::get(context);
        auto f64 = Float64Type::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto toInt32 = FunctionType::get(context, {f64}, {i32});

        struct ReadKind {
            StringRef name;
            StringRef bitsName;
            Type array;
            Type key;
        };
        SmallVector<ReadKind> kinds;
        if (trustedBindings) {
            kinds.push_back({"__tsnet_read_uint32_array", "__tsnet_read_uint32_bits", array, f64});
            kinds.push_back({"__tsnet_read_uint32_array_at", "__tsnet_read_uint32_bits_at", array, i32});
        }
        if (trustedNumericBindings)
            kinds.push_back({"__tsnet_read_numeric_array", "__tsnet_read_numeric_bits", numericArray, number});
        SmallVector<BitwiseRead> matched;
        module.walk([&](func::CallOp read) {
            if (read.getNumResults() != 1 || read.getNumOperands() != 2) return;
            func::FuncOp bits;
            for (auto kind : kinds) {
                if (!intrinsic(read, kind.name,
                    FunctionType::get(context, {kind.array, kind.key}, {number}))) continue;
                auto target = module.lookupSymbol<func::FuncOp>(kind.bitsName);
                if (target && target.isPrivate() && target.isExternal() &&
                    target.getFunctionType() == FunctionType::get(context, {kind.array, kind.key}, {i32}))
                    bits = target;
                break;
            }
            if (!bits) return;

            tsnet::NumberPayloadOp payload;
            tsnet::NumberDefinedOp defined;
            unsigned uses = 0;
            for (auto &use : read.getResult(0).getUses()) {
                ++uses;
                if (auto projection = dyn_cast<tsnet::NumberPayloadOp>(use.getOwner());
                    projection && !payload) payload = projection;
                else if (auto projection = dyn_cast<tsnet::NumberDefinedOp>(use.getOwner());
                    projection && !defined) defined = projection;
                else return;
            }
            if (uses != 2 || !payload || !defined ||
                !payload->getResult(0).hasOneUse() || !defined->getResult(0).hasOneUse()) return;
            auto select = dyn_cast<arith::SelectOp>(*payload->getResult(0).getUsers().begin());
            if (!select || *defined->getResult(0).getUsers().begin() != select.getOperation() ||
                select.getCondition() != defined->getResult(0) ||
                select.getTrueValue() != payload->getResult(0)) return;
            FloatAttr fallback;
            if (!matchPattern(select.getFalseValue(), m_Constant(&fallback)) ||
                !fallback.getValue().isNaN()) return;

            SmallVector<func::CallOp> conversions;
            for (auto &use : select.getResult().getUses()) {
                auto convert = dyn_cast<func::CallOp>(use.getOwner());
                if (!intrinsic(convert, "__tsnet_int32", toInt32) ||
                    convert.getNumOperands() != 1 || convert.getOperand(0) != select.getResult()) return;
                conversions.push_back(convert);
            }
            if (!conversions.empty())
                matched.push_back({read, bits, payload, defined, select, std::move(conversions)});
        });

        for (auto &candidate : matched) {
            OpBuilder builder(candidate.read);
            func::FuncOp bits = candidate.bits;
            Value key = candidate.read.getOperand(1);
            if (candidate.read.getCallee() == "__tsnet_read_numeric_array") {
                auto packed = key.getDefiningOp<tsnet::NumberPackOp>();
                IntegerAttr defined;
                if (packed && matchPattern(packed->getOperand(1), m_Constant(&defined)) &&
                    defined.getValue().isOne()) {
                    auto promoted = packed->getOperand(0).getDefiningOp<arith::SIToFPOp>();
                    if (promoted && promoted.getIn().getType().isSignlessInteger(32)) {
                        auto at = module.lookupSymbol<func::FuncOp>("__tsnet_read_numeric_bits_at");
                        if (at && at.isPrivate() && at.isExternal() &&
                            at.getFunctionType() == FunctionType::get(context, {numericArray, i32}, {i32})) {
                            bits = at;
                            key = promoted.getIn();
                        }
                    }
                }
            }
            Value integer = builder.create<func::CallOp>(candidate.read.getLoc(), bits,
                ValueRange{candidate.read.getOperand(0), key}).getResult(0);
            for (auto convert : candidate.conversions) {
                convert.getResult(0).replaceAllUsesWith(integer);
                convert.erase();
            }
            candidate.select.erase();
            candidate.payload.erase();
            candidate.defined.erase();
            candidate.read.erase();
        }
    }
};
}

void registerFoldUint32BitwiseReads() { mlir::PassRegistration<FoldUint32BitwiseReads>(); }

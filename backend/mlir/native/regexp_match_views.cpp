#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/DenseSet.h"
#include "llvm/ADT/SetVector.h"
#include <algorithm>
#include <limits>

namespace {
using namespace mlir;

func::CallOp callTo(Value value, StringRef symbol, unsigned operands) {
    auto call = value.getDefiningOp<func::CallOp>();
    return call && call.getCallee() == symbol && call.getNumOperands() == operands ? call : func::CallOp{};
}

bool literalString(Value value, StringRef expected) {
    auto constant = value.getDefiningOp<tsnet::StringConstantOp>();
    return constant && constant->getAttrOfType<StringAttr>("value").getValue() == expected;
}

bool isExecCall(func::CallOp call) {
    if (call.getCallee() != "__tsnet_call_argument" || call.getNumOperands() != 3 || call.getNumResults() != 1) return false;
    auto getter = callTo(call.getOperand(0), "__tsnet_index_get", 2);
    if (!getter || getter.getOperand(0) != call.getOperand(1)) return false;
    auto box = callTo(getter.getOperand(1), "__tsnet_box_string", 1);
    return box && literalString(box.getOperand(0), "exec");
}

std::optional<int> captureIndex(Value key) {
    auto pack = key.getDefiningOp<tsnet::NumberPackOp>();
    FloatAttr index;
    IntegerAttr defined;
    if (!pack || !matchPattern(pack->getOperand(0), m_Constant(&index)) ||
        !matchPattern(pack->getOperand(1), m_Constant(&defined)) || defined.getValue().isZero()) return std::nullopt;
    double number = index.getValueAsDouble();
    if (!(number >= 0 && number <= std::numeric_limits<int>::max())) return std::nullopt;
    int integer = static_cast<int>(number);
    return integer == number ? std::optional<int>{integer} : std::nullopt;
}

struct MatchUse {
    func::CallOp call;
    std::optional<int> capture;
};
struct MatchPlan {
    func::CallOp call;
    int highestCapture = 0;
    llvm::SmallVector<MatchUse> projections;
};

bool analyze(MatchPlan &plan) {
    llvm::SetVector<Value> aliases;
    aliases.insert(plan.call.getResult(0));
    for (unsigned i = 0; i < aliases.size(); i++) {
        if (aliases.size() > 24) return false;
        for (auto &use : aliases[i].getUses()) {
            Operation *op = use.getOwner();
            if (isa<cf::BranchOp, cf::CondBranchOp>(op)) {
                auto argument = cast<BranchOpInterface>(op).getSuccessorBlockArgument(use.getOperandNumber());
                if (!argument) return false;
                aliases.insert(*argument);
                continue;
            }
            auto call = dyn_cast<func::CallOp>(op);
            if (!call) return false;
            auto name = call.getCallee();
            if (name == "__tsnet_truthy" || name == "__tsnet_nullish" || name == "__tsnet_is_undefined") continue;
            if (name == "__tsnet_equal" && call.getNumOperands() == 2) {
                auto other = call.getOperand(1 - use.getOperandNumber());
                if (callTo(other, "__tsnet_null", 0) || callTo(other, "__tsnet_undefined", 0)) continue;
            }
            if (use.getOperandNumber() != 0 || call.getNumOperands() != 2) return false;
            if (name == "__tsnet_property_get_number" && literalString(call.getOperand(1), "index")) {
                plan.projections.push_back({call, std::nullopt});
            } else if (name == "__tsnet_index_get_number_key") {
                auto index = captureIndex(call.getOperand(1));
                if (!index) return false;
                plan.highestCapture = std::max(plan.highestCapture, *index);
                plan.projections.push_back({call, index});
            } else return false;
        }
    }
    return !plan.projections.empty();
}

func::CallOp captureLength(func::CallOp capture) {
    if (!capture->hasOneUse()) return {};
    auto next = dyn_cast_or_null<func::CallOp>(capture->getNextNode());
    return next && next.getCallee() == "__tsnet_property_get_number" && next.getNumOperands() == 2 &&
        next.getLoc() == capture.getLoc() && next.getOperand(0) == capture.getResult(0) && literalString(next.getOperand(1), "length")
        ? next : func::CallOp{};
}

struct RegExpMatchViews final : PassWrapper<RegExpMatchViews, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RegExpMatchViews)
    StringRef getArgument() const override { return "tsnet-regexp-match-views"; }
    StringRef getDescription() const override { return "Keep nonescaping regular expression match results in CLR storage"; }

    void runOnOperation() override {
        SymbolTable symbols(getOperation());
        auto *context = &getContext();
        auto value = tsnet::ValueType::get(context);
        auto text = tsnet::StringType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto i1 = IntegerType::get(context, 1);
        auto imported = [&](StringRef name, TypeRange arguments, Type result) -> func::FuncOp {
            auto function = symbols.lookup<func::FuncOp>(name);
            return function && function.isPrivate() && function.isExternal() &&
                llvm::equal(function.getArgumentTypes(), arguments) && function.getNumResults() == 1 &&
                function.getResultTypes().front() == result ? function : func::FuncOp{};
        };
        auto view = imported("__tsnet_regexp_match_view", {value, value, value, i32}, value);
        auto capture = imported("__tsnet_regexp_capture", {value, i32}, value);
        auto length = imported("__tsnet_regexp_capture_length", {value, i32}, number);
        auto index = imported("__tsnet_regexp_match_index", {value}, number);
        if (!view || !capture || !index) return;
        if (!imported("__tsnet_call_argument", {value, value, value}, value) ||
            !imported("__tsnet_index_get", {value, value}, value) ||
            !imported("__tsnet_box_string", {text}, value) ||
            !imported("__tsnet_index_get_number_key", {value, number}, value) ||
            !imported("__tsnet_property_get_number", {value, text}, number) ||
            !imported("__tsnet_truthy", {value}, i1) || !imported("__tsnet_nullish", {value}, i1) ||
            !imported("__tsnet_is_undefined", {value}, i1) || !imported("__tsnet_equal", {value, value}, i1) ||
            !imported("__tsnet_null", {}, value) || !imported("__tsnet_undefined", {}, value)) return;

        for (auto function : getOperation().getOps<func::FuncOp>()) {
            llvm::SmallVector<MatchPlan> plans;
            for (Block &block : function.getBody()) for (Operation &op : block) {
                auto call = dyn_cast<func::CallOp>(op);
                if (!call || !isExecCall(call)) continue;
                MatchPlan plan{call};
                if (analyze(plan)) plans.push_back(std::move(plan));
            }

            llvm::SmallDenseSet<Operation *> replaced;
            for (auto &plan : plans) {
                for (auto &use : plan.projections) {
                    if (!replaced.insert(use.call.getOperation()).second) continue;
                    OpBuilder builder(use.call);
                    auto location = use.call.getLoc();
                    llvm::SmallVector<Value, 2> operands{use.call.getOperand(0)};
                    if (use.capture) operands.push_back(builder.create<arith::ConstantIntOp>(location, *use.capture, 32));
                    auto query = use.capture && length ? captureLength(use.call) : func::CallOp{};
                    auto replacement = builder.create<func::CallOp>(location,
                        query ? length : use.capture ? capture : index, operands);
                    if (query) {
                        query->replaceAllUsesWith(replacement->getResults());
                        query.erase();
                    } else use.call->replaceAllUsesWith(replacement->getResults());
                    use.call.erase();
                }
            }
            for (auto &plan : plans) {
                OpBuilder builder(plan.call);
                auto location = plan.call.getLoc();
                llvm::SmallVector<Value, 4> operands(plan.call.operand_begin(), plan.call.operand_end());
                operands.push_back(builder.create<arith::ConstantIntOp>(location, plan.highestCapture, 32));
                auto replacement = builder.create<func::CallOp>(location, view, operands);
                plan.call->replaceAllUsesWith(replacement->getResults());
                plan.call.erase();
            }
        }
    }
};
}

void registerRegExpMatchViews() { mlir::PassRegistration<RegExpMatchViews>(); }

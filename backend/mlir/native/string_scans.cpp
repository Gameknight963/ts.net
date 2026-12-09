#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/STLExtras.h"
#include <iterator>

namespace {
using namespace mlir;

struct Imports {
    func::FuncOp requireString, readCharCode, scan;
};

func::FuncOp external(ModuleOp module, StringRef name, TypeRange inputs, TypeRange results) {
    auto function = module.lookupSymbol<func::FuncOp>(name);
    return function && function.isExternal() && function.isPrivate() &&
        llvm::equal(function.getArgumentTypes(), inputs) && llvm::equal(function.getResultTypes(), results)
        ? function : func::FuncOp{};
}

bool calls(func::CallOp call, func::FuncOp function) {
    return call && function && call.getCallee() == function.getSymName();
}

bool constantBoolean(Value value, bool expected) {
    IntegerAttr literal;
    return matchPattern(value, m_Constant(&literal)) && literal.getValue() == unsigned(expected);
}

bool onlyOperations(Block *block, ArrayRef<Operation *> allowed) {
    return llvm::all_of(*block, [&](Operation &op) { return llvm::is_contained(allowed, &op); });
}

bool onlyPredecessor(Block *block, Block *expected) {
    return block->getSinglePredecessor() == expected;
}

bool outsideUses(Value value, ArrayRef<Block *> body) {
    return llvm::any_of(value.getUsers(), [&](Operation *op) {
        return !llvm::is_contained(body, op->getBlock());
    });
}

bool rewriteScan(Block &header, DominanceInfo &dominance, const Imports &imports) {
    if (header.isEntryBlock() || header.getNumArguments() != 1 || !header.getArgument(0).getType().isF64()) return false;
    auto index = header.getArgument(0);
    auto bounds = dyn_cast<cf::CondBranchOp>(header.getTerminator());
    if (!bounds || !bounds.getTrueDestOperands().empty()) return false;
    auto less = bounds.getCondition().getDefiningOp<arith::CmpFOp>();
    if (!less || less.getPredicate() != arith::CmpFPredicate::OLT || less.getLhs() != index ||
        less.getFastmath() != arith::FastMathFlags::none || !less.getResult().hasOneUse() ||
        !onlyOperations(&header, {less, bounds})) return false;
    auto length = less.getRhs().getDefiningOp<tsnet::StringLengthOp>();
    if (!length || !dominance.isReachableFromEntry(&header)) return false;
    Value text = length->getOperand(0);

    Block *check = bounds.getTrueDest(), *merge = nullptr;
    if (check == &header || !onlyPredecessor(check, &header)) return false;
    Operation *checkEnd = check->getTerminator();
    auto decision = dyn_cast<cf::CondBranchOp>(checkEnd);
    Value condition;
    if (decision) {
        condition = decision.getCondition();
        if (!bounds.getFalseDestOperands().empty()) return false;
    } else {
        auto branch = dyn_cast<cf::BranchOp>(checkEnd);
        if (!branch || branch.getDestOperands().size() != 1 || bounds.getFalseDestOperands().size() != 1 ||
            !constantBoolean(bounds.getFalseDestOperands().front(), false)) return false;
        merge = branch.getDest();
        if (merge != bounds.getFalseDest() || merge == check || merge == &header || merge->getNumArguments() != 1 ||
            std::distance(merge->pred_begin(), merge->pred_end()) != 2) return false;
        decision = dyn_cast<cf::CondBranchOp>(merge->getTerminator());
        if (!decision || decision.getCondition() != merge->getArgument(0) || !onlyOperations(merge, {decision})) return false;
        condition = branch.getDestOperands().front();
    }
    if (!decision.getTrueDestOperands().empty() || !decision.getFalseDestOperands().empty()) return false;

    auto negation = condition.getDefiningOp<arith::XOrIOp>();
    if (negation) {
        if (!constantBoolean(negation.getRhs(), true)) return false;
        condition = negation.getLhs();
    }
    auto compare = condition.getDefiningOp<arith::CmpFOp>();
    if (!compare || compare.getFastmath() != arith::FastMathFlags::none || (compare.getPredicate() != arith::CmpFPredicate::OEQ &&
                     compare.getPredicate() != arith::CmpFPredicate::UNE)) return false;
    bool trueOnMatch = (compare.getPredicate() == arith::CmpFPredicate::OEQ) != bool(negation);
    Block *step = trueOnMatch ? decision.getFalseDest() : decision.getTrueDest();
    Block *exit = trueOnMatch ? decision.getTrueDest() : decision.getFalseDest();
    if (step == &header || step == check || step == merge || exit == &header || exit == check || exit == merge ||
        exit == step || !onlyPredecessor(step, merge ? merge : check) ||
        (merge ? trueOnMatch : exit != bounds.getFalseDest())) return false;

    auto read = compare.getLhs().getDefiningOp<func::CallOp>();
    Value needle = compare.getRhs();
    if (!calls(read, imports.readCharCode)) {
        read = needle.getDefiningOp<func::CallOp>();
        needle = compare.getLhs();
    }
    if (!calls(read, imports.readCharCode) || read->getBlock() != check || needle == index ||
        !dominance.dominates(needle, bounds) || !dominance.dominates(text, bounds)) return false;
    auto packed = read.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
    if (!packed || packed->getOperand(0) != index || !constantBoolean(packed->getOperand(1), true)) return false;

    auto require = read.getOperand(0).getDefiningOp<func::CallOp>();
    if (read.getOperand(0) != text) {
        auto checkedText = text.getDefiningOp<func::CallOp>();
        if (!calls(require, imports.requireString) || !calls(checkedText, imports.requireString) ||
            !llvm::equal(require.getOperands(), checkedText.getOperands())) return false;
    }
    if (!onlyOperations(check, {require, packed, read, compare, negation, checkEnd})) return false;

    auto back = dyn_cast<cf::BranchOp>(step->getTerminator());
    if (!back || back.getDest() != &header || back.getDestOperands().size() != 1) return false;
    auto increment = back.getDestOperands().front().getDefiningOp<arith::AddFOp>();
    FloatAttr one;
    if (!increment || increment.getFastmath() != arith::FastMathFlags::none || increment.getLhs() != index ||
        !matchPattern(increment.getRhs(), m_Constant(&one)) || one.getValueAsDouble() != 1.0 ||
        !onlyOperations(step, {increment, back})) return false;

    SmallVector<Block *> body{check, step};
    if (merge) body.push_back(merge);
    for (Block *block : body) {
        auto escapes = [&](Value value) { return outsideUses(value, body); };
        if (llvm::any_of(block->getArguments(), escapes)) return false;
        for (Operation &op : *block)
            if (llvm::any_of(op.getResults(), escapes)) return false;
    }

    OpBuilder builder(bounds);
    auto result = builder.create<func::CallOp>(read.getLoc(), imports.scan, ValueRange{text, index, needle});
    index.replaceUsesWithIf(result.getResult(0), [&](OpOperand &use) {
        Block *block = use.getOwner()->getBlock();
        return block != &header && !llvm::is_contained(body, block);
    });
    builder.create<cf::BranchOp>(bounds.getLoc(), exit);
    bounds.erase();
    for (Block *block : body) block->dropAllReferences();
    for (Block *block : body) block->erase();
    return true;
}

struct StringScans final : PassWrapper<StringScans, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringScans)
    StringRef getArgument() const override { return "tsnet-string-scans"; }
    StringRef getDescription() const override { return "Use a span search for effect-free code-unit scans"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        Type string = tsnet::StringType::get(context), number = tsnet::NumberType::get(context);
        Type f64 = Float64Type::get(context), i1 = IntegerType::get(context, 1);
        Imports imports{
            external(module, "__tsnet_require_string", {string, i1}, {string}),
            external(module, "__tsnet_read_char_code", {string, number}, {f64}),
            external(module, "__tsnet_scan_code_unit", {string, f64, f64}, {f64}),
        };
        if (!imports.readCharCode || !imports.scan) return;
        for (auto function : module.getOps<func::FuncOp>()) {
            if (function.isExternal() || function.getBody().hasOneBlock()) continue;
            bool changed;
            do {
                DominanceInfo dominance(function);
                changed = llvm::any_of(function.getBody(), [&](Block &block) {
                    return rewriteScan(block, dominance, imports);
                });
            } while (changed);
        }
    }
};
} // namespace

void registerStringScans() { mlir::PassRegistration<StringScans>(); }

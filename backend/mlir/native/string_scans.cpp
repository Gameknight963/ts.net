#include "tsnet_dialect.h"
#include "static_storage.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Interfaces/SideEffectInterfaces.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/STLExtras.h"
#include <iterator>

namespace {
using namespace mlir;

struct Imports {
    func::FuncOp requireString, readCharCode, scan, scanAny;
};

struct ScanBody {
    SmallVector<arith::CmpFOp, 3> comparisons;
    SmallVector<Block *, 8> blocks;
    Operation *negation = nullptr;
    Block *step = nullptr, *exit = nullptr;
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

bool singleNeedle(cf::CondBranchOp bounds, Block *check, ScanBody &body) {
    Block *header = bounds->getBlock(), *merge = nullptr;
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
        if (merge != bounds.getFalseDest() || merge == check || merge == header || merge->getNumArguments() != 1 ||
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
    if (!onlyPredecessor(step, merge ? merge : check) || (merge ? trueOnMatch : exit != bounds.getFalseDest()))
        return false;
    body.comparisons.push_back(compare);
    body.blocks.push_back(check);
    if (merge) body.blocks.push_back(merge);
    body.negation = negation;
    body.step = step;
    body.exit = exit;
    return true;
}

bool multipleNeedles(cf::CondBranchOp bounds, Block *check, ScanBody &body) {
    auto decision = dyn_cast<cf::CondBranchOp>(check->getTerminator());
    if (!decision || !bounds.getFalseDestOperands().empty()) return false;
    auto first = decision.getCondition().getDefiningOp<arith::CmpFOp>();
    if (!first || first->getBlock() != check) return false;
    Block *exit = bounds.getFalseDest();
    Block *header = bounds->getBlock();
    body.comparisons.push_back(first);
    body.blocks.push_back(check);

    // Each short-circuit OR forwards true or the next comparison to a join.
    while (body.comparisons.size() < 3) {
        auto matched = decision.getTrueDestOperands();
        if (matched.size() != 1 || !constantBoolean(matched.front(), true) ||
            !decision.getFalseDestOperands().empty()) return false;
        Block *join = decision.getTrueDest(), *next = decision.getFalseDest();
        if (join == header || next == header || join == exit || next == exit || join == next ||
            llvm::is_contained(body.blocks, join) || llvm::is_contained(body.blocks, next) ||
            !onlyPredecessor(next, decision->getBlock()) || join->getNumArguments() != 1 ||
            std::distance(join->pred_begin(), join->pred_end()) != 2) return false;

        auto edge = dyn_cast<cf::BranchOp>(next->getTerminator());
        if (!edge || edge.getDest() != join || edge.getDestOperands().size() != 1) return false;
        auto compare = edge.getDestOperands().front().getDefiningOp<arith::CmpFOp>();
        if (!compare || compare->getBlock() != next) return false;
        body.comparisons.push_back(compare);
        body.blocks.append({next, join});
        decision = dyn_cast<cf::CondBranchOp>(join->getTerminator());
        if (!decision || decision.getCondition() != join->getArgument(0) || !onlyOperations(join, {decision})) return false;
        if (decision.getTrueDest() == exit && decision.getTrueDestOperands().empty() && decision.getFalseDestOperands().empty()) {
            body.step = decision.getFalseDest();
            body.exit = exit;
            return onlyPredecessor(body.step, join);
        }
    }
    return false;
}

Value priorStaticValue(tsnet::StaticReadOp read, Block &header, const ScanBody &body) {
    Block *entry = nullptr;
    for (Block *predecessor : header.getPredecessors()) {
        if (predecessor == body.step) continue;
        if (entry) return {};
        entry = predecessor;
    }

    auto slot = read->getAttrOfType<StringAttr>("slot");
    SmallVector<Block *, 8> visited;
    while (entry && visited.size() < 8 && entry != &header && !llvm::is_contained(body.blocks, entry) &&
           !llvm::is_contained(visited, entry)) {
        visited.push_back(entry);
        for (Operation &op : llvm::reverse(*entry)) {
            if (auto previous = dyn_cast<tsnet::StaticReadOp>(op)) {
                if (previous->getAttrOfType<StringAttr>("slot") == slot &&
                    previous->getResult(0).getType() == read->getResult(0).getType()) return previous->getResult(0);
            } else if (isa<tsnet::StaticResetOp, tsnet::StaticMarkOp, tsnet::StaticInitializeOp, tsnet::StaticWriteOp>(op) ||
                       (!isa<cf::BranchOp, cf::CondBranchOp>(op) && !isMemoryEffectFree(&op))) return {};
        }
        entry = entry->getSinglePredecessor();
    }
    return {};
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

    Block *check = bounds.getTrueDest();
    if (check == &header || !onlyPredecessor(check, &header)) return false;
    ScanBody body;
    if (!singleNeedle(bounds, check, body)) {
        if (!imports.scanAny || !multipleNeedles(bounds, check, body)) return false;
    }
    if (body.step == &header || body.exit == &header || body.step == body.exit ||
        llvm::is_contained(body.blocks, body.step) || llvm::is_contained(body.blocks, body.exit)) return false;
    body.blocks.push_back(body.step);

    auto compare = body.comparisons.front();

    auto read = compare.getLhs().getDefiningOp<func::CallOp>();
    Value needle = compare.getRhs();
    if (!calls(read, imports.readCharCode)) {
        read = needle.getDefiningOp<func::CallOp>();
        needle = compare.getLhs();
    }
    if (!calls(read, imports.readCharCode) || read->getBlock() != check || !dominance.dominates(text, bounds)) return false;
    auto packed = read.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
    if (!packed || packed->getOperand(0) != index || !constantBoolean(packed->getOperand(1), true)) return false;

    auto require = read.getOperand(0).getDefiningOp<func::CallOp>();
    if (read.getOperand(0) != text) {
        auto checkedText = text.getDefiningOp<func::CallOp>();
        if (!calls(require, imports.requireString) || !calls(checkedText, imports.requireString) ||
            !llvm::equal(require.getOperands(), checkedText.getOperands())) return false;
    }
    SmallVector<Value, 5> operands{text, index};
    for (auto match : body.comparisons) {
        bool first = match == compare;
        if (match.getFastmath() != arith::FastMathFlags::none ||
            (body.comparisons.size() > 1 && match.getPredicate() != arith::CmpFPredicate::OEQ)) return false;
        if (match.getLhs() == read.getResult(0)) needle = match.getRhs();
        else if (match.getRhs() == read.getResult(0)) needle = match.getLhs();
        else return false;
        if (needle == index) return false;
        auto load = needle.getDefiningOp<tsnet::StaticReadOp>();
        Block *block = match->getBlock();
        if (!dominance.dominates(needle, bounds)) {
            if (!load || load->getBlock() != block || body.comparisons.size() == 1) return false;
            needle = priorStaticValue(load, header, body);
            if (!needle || !dominance.dominates(needle, bounds)) return false;
        }
        auto *end = block->getTerminator();
        if (first ? !onlyOperations(check, {require, packed, read, match, body.negation, load, end}) :
                    !onlyOperations(block, {match, load, end})) return false;
        operands.push_back(needle);
    }

    auto back = dyn_cast<cf::BranchOp>(body.step->getTerminator());
    if (!back || back.getDest() != &header || back.getDestOperands().size() != 1) return false;
    auto increment = back.getDestOperands().front().getDefiningOp<arith::AddFOp>();
    FloatAttr one;
    if (!increment || increment.getFastmath() != arith::FastMathFlags::none || increment.getLhs() != index ||
        !matchPattern(increment.getRhs(), m_Constant(&one)) || one.getValueAsDouble() != 1.0 ||
        !onlyOperations(body.step, {increment, back})) return false;

    for (Block *block : body.blocks) {
        auto escapes = [&](Value value) { return outsideUses(value, body.blocks); };
        if (llvm::any_of(block->getArguments(), escapes)) return false;
        for (Operation &op : *block)
            if (llvm::any_of(op.getResults(), escapes)) return false;
    }

    OpBuilder builder(bounds);
    auto replacement = body.comparisons.size() == 1 ? imports.scan : imports.scanAny;
    if (operands.size() == 4) operands.push_back(operands.back());
    auto result = builder.create<func::CallOp>(read.getLoc(), replacement, operands);
    index.replaceUsesWithIf(result.getResult(0), [&](OpOperand &use) {
        Block *block = use.getOwner()->getBlock();
        return block != &header && !llvm::is_contained(body.blocks, block);
    });
    builder.create<cf::BranchOp>(bounds.getLoc(), body.exit);
    bounds.erase();
    for (Block *block : body.blocks) block->dropAllReferences();
    for (Block *block : body.blocks) block->erase();
    return true;
}

struct StringScans final : PassWrapper<StringScans, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringScans)
    StringScans() = default;
    StringScans(const StringScans &other) : PassWrapper(other) {}

    Option<bool> allowScans{*this, "allow-scans", llvm::cl::desc("Enable code-unit scans"), llvm::cl::init(true)};
    Option<bool> allowAny{*this, "allow-any", llvm::cl::desc("Enable scans with multiple code units"), llvm::cl::init(true)};
    Option<bool> foldGuards{*this, "fold-guards", llvm::cl::desc("Combine optional string projections at a runtime guard"), llvm::cl::init(false)};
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
            allowAny ? external(module, "__tsnet_scan_any_code_unit", {string, f64, f64, f64, f64}, {f64}) : func::FuncOp{},
        };
        if (allowScans && imports.readCharCode && imports.scan) {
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
        // Scan recognition still needs to see the original two-argument guard.
        if (!foldGuards || !imports.requireString) return;
        auto requireNullable = external(module, "__tsnet_require_nullable_string",
            {tsnet::OptionalStringType::get(context)}, {string});
        if (!requireNullable) return;
        module.walk([&](func::CallOp call) {
            if (!calls(call, imports.requireString)) return;
            auto payload = call.getOperand(0).getDefiningOp<tsnet::StringPayloadOp>();
            auto defined = call.getOperand(1).getDefiningOp<tsnet::StringDefinedOp>();
            if (!payload || !defined || payload->getOperand(0) != defined->getOperand(0)) return;
            OpBuilder builder(call);
            auto checked = builder.create<func::CallOp>(call.getLoc(), requireNullable, ValueRange{payload->getOperand(0)});
            call.getResult(0).replaceAllUsesWith(checked.getResult(0));
            call.erase();
        });
    }
};
} // namespace

void registerStringScans() { mlir::PassRegistration<StringScans>(); }

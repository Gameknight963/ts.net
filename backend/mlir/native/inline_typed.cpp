#include "tsnet_dialect.h"
#include "inline_typed.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "mlir/Pass/PassManager.h"
#include "mlir/Pass/PassRegistry.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/DenseSet.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallPtrSet.h"
#include "llvm/ADT/StringExtras.h"

namespace {
using namespace mlir;

using CallCounts = llvm::DenseMap<Operation *, unsigned>;
using DirectCalls = llvm::DenseMap<Operation *, SmallVector<func::FuncOp, 4>>;
constexpr unsigned largeBody = 1000;

bool keepSeparate(func::FuncOp function, const CallCounts &counts, const DirectCalls &calls, bool &hasProof) {
    unsigned sites = counts.lookup(function);
    if (sites == 0 || function.getSymName() == "__tsnet_initialize" ||
        function.getSymName() == "__tsnet_body") return false;

    unsigned operations = 0;
    bool hasTsnetOperation = false;
    if (function.walk([&](Operation *op) {
            if (isa<tsnet::ProvenStringOp, tsnet::ProvenNumberOp>(op)) {
                hasProof = true;
                if (sites > 1) return WalkResult::interrupt();
            }
            if (operations < largeBody) ++operations;
            hasTsnetOperation |= isa_and_nonnull<tsnet::Dialect>(op->getDialect());
            return WalkResult::advance();
        }).wasInterrupted())
        return false;
    if (operations >= largeBody && hasTsnetOperation) return true;
    if (sites == 1) return false;

    // A small wrapper can become large after absorbing its single-use
    // helpers. Shared helpers get their own decision and are not counted here.
    SmallVector<func::FuncOp> work{function};
    llvm::SmallPtrSet<Operation *, 16> visited{function};
    while (!work.empty()) {
        auto targets = calls.find(work.pop_back_val());
        if (targets == calls.end()) continue;
        for (auto callee : targets->second) {
            if (counts.lookup(callee) != 1 || !visited.insert(callee).second) continue;
            if (callee.walk([&](Operation *op) {
                    if (operations < largeBody) ++operations;
                    hasTsnetOperation |= isa_and_nonnull<tsnet::Dialect>(op->getDialect());
                    return operations >= largeBody && hasTsnetOperation ? WalkResult::interrupt() : WalkResult::advance();
                }).wasInterrupted())
                return true;
            work.push_back(callee);
        }
    }
    return false;
}

void keepIndependentBodies(const CallCounts &counts, const llvm::DenseMap<Operation *, Operation *> &callers,
                           const llvm::DenseSet<Operation *> &singleUse, llvm::DenseSet<Operation *> &kept) {
    llvm::DenseMap<Operation *, SmallVector<Operation *, 2>> groups;
    for (auto *function : singleUse) {
        llvm::SmallPtrSet<Operation *, 16> chain{function};
        Operation *owner = function;
        while (counts.lookup(owner) == 1) {
            owner = callers.lookup(owner);
            if (!chain.insert(owner).second || singleUse.contains(owner)) {
                // A nested candidate contributes to its enclosing body only.
                owner = nullptr;
                break;
            }
        }
        if (owner) groups[owner].push_back(function);
    }
    for (const auto &group : groups)
        if (group.second.size() > 1) kept.insert(group.second.begin(), group.second.end());
}

struct InlineTyped final : PassWrapper<InlineTyped, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(InlineTyped)
    InlineTyped() = default;
    InlineTyped(const InlineTyped &other) : PassWrapper(other) {}
    Option<std::string> inlineFunction{*this, "inline-function",
        llvm::cl::desc("Inline one otherwise retained function named by its hexadecimal symbol")};
    StringRef getArgument() const override { return "tsnet-inline-typed"; }
    StringRef getDescription() const override { return "Inline typed calls while keeping large bodies separate"; }

    void runOnOperation() override {
        ModuleOp module = getOperation();
        CallCounts counts;
        DirectCalls calls;
        llvm::DenseMap<Operation *, Operation *> callers;
        module.walk([&](func::CallOp call) {
            auto caller = call->getParentOfType<func::FuncOp>();
            auto callee = SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(call, call.getCalleeAttr());
            if (!caller || !callee || callee.isExternal() ||
                caller->getParentOp() != module || callee->getParentOp() != module) return;
            ++counts[callee];
            calls[caller].push_back(callee);
            callers[callee] = caller;
        });

        llvm::DenseSet<Operation *> shared, singleUse, withProof, kept;
        for (auto function : module.getOps<func::FuncOp>()) {
            bool hasProof = false;
            if (!keepSeparate(function, counts, calls, hasProof)) continue;
            if (counts.lookup(function) > 1) shared.insert(function);
            else {
                singleUse.insert(function);
                if (hasProof) withProof.insert(function);
            }
        }
        kept.insert(shared.begin(), shared.end());
        for (auto *function : llvm::make_early_inc_range(singleUse)) {
            // Let an already retained shared wrapper absorb its private helper.
            if (shared.contains(callers.lookup(function))) singleUse.erase(function);
            else if (!withProof.contains(function)) kept.insert(function);
        }
        // A proof-dependent body can usually specialize in its caller. Limit
        // that growth when independent large bodies would meet in one caller.
        // Keep the groups stable when the emitter retries one function inline.
        keepIndependentBodies(counts, callers, singleUse, kept);

        std::string keptNames;
        for (auto function : module.getOps<func::FuncOp>()) {
            if (!kept.contains(function)) continue;
            auto hexName = llvm::toHex(function.getSymName());
            if (hexName == inlineFunction.getValue()) continue;
            auto mark = UnitAttr::get(&getContext());
            function->setAttr(tsnet::keepCallAttr, mark);
            if (!keptNames.empty()) keptNames += ',';
            keptNames += hexName;
        }
        if (!keptNames.empty()) module->setAttr("tsnet.kept_large_calls", StringAttr::get(&getContext(), keptNames));

        OpPassManager inliner(ModuleOp::getOperationName());
        auto result = parsePassPipeline("inline{default-pipeline=\"canonicalize{top-down=false}\"}", inliner);
        if (succeeded(result)) result = runPipeline(inliner, module);
        if (failed(result)) return signalPassFailure();
        for (auto function : module.getOps<func::FuncOp>()) function->removeAttr(tsnet::keepCallAttr);
    }
};
}

void registerInlineTyped() { mlir::PassRegistration<InlineTyped>(); }

#include "tsnet_dialect.h"
#include "inline_typed.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "mlir/Pass/PassManager.h"
#include "mlir/Pass/PassRegistry.h"
#include "mlir/Transforms/GreedyPatternRewriteDriver.h"
#include "mlir/Transforms/Inliner.h"
#include "mlir/Transforms/Passes.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/DenseSet.h"
#include "llvm/ADT/SCCIterator.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallPtrSet.h"
#include "llvm/ADT/StringExtras.h"

namespace {
using namespace mlir;

using CallCounts = llvm::DenseMap<Operation *, unsigned>;
using DirectCalls = llvm::DenseMap<Operation *, SmallVector<func::FuncOp, 4>>;
constexpr unsigned largeBody = 1000;
constexpr unsigned inliningIterations = 4;

llvm::SmallPtrSet<CallGraphNode *, 8> recursiveTargetsToKeep(const CallGraph &graph, const DirectCalls &calls) {
    llvm::SmallPtrSet<CallGraphNode *, 8> targets;
    // Repeated inlining can multiply the size of a mutually recursive group.
    // Leave room for the ordinary four inliner sweeps when estimating its size.
    constexpr unsigned limit = largeBody / inliningIterations;
    for (auto component = llvm::scc_begin(&graph); !component.isAtEnd(); ++component) {
        if (component->size() < 2) continue;
        llvm::SmallPtrSet<Operation *, 8> members;
        for (auto *node : *component)
            if (!node->isExternal()) members.insert(node->getCallableRegion()->getParentOp());

        unsigned size = 0;
        for (auto *node : *component) {
            if (node->isExternal()) continue;
            Region *body = node->getCallableRegion();
            auto outgoing = calls.find(body->getParentOp());
            // Count call sites, including multiple calls to one target. Even
            // small bodies can grow rapidly when inlining duplicates a cycle.
            if ((outgoing != calls.end() && llvm::count_if(outgoing->second, [&](func::FuncOp target) {
                    return members.contains(target);
                }) > 1) ||
                body->walk([&](Operation *) {
                    return ++size >= limit ? WalkResult::interrupt() : WalkResult::advance();
                }).wasInterrupted()) {
                targets.insert(component->begin(), component->end());
                break;
            }
        }
    }
    return targets;
}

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
    // Repeatedly expanding a loop body into its caller can leave the CLR with
    // a much larger method than the MLIR size of the callee suggests.
    constexpr unsigned sharedLoopBudget = 400;
    if (operations < sharedLoopBudget || !hasTsnetOperation) return false;
    DominanceInfo dominance(function);
    return llvm::any_of(function.getBody(), [&](Block &block) {
        return llvm::any_of(block.getSuccessors(), [&](Block *next) {
            return dominance.dominates(next, &block);
        });
    });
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

bool callsBackInto(func::FuncOp function, Operation *caller, const DirectCalls &calls) {
    SmallVector<Operation *> work{function};
    llvm::SmallPtrSet<Operation *, 16> visited;
    while (!work.empty()) {
        auto *current = work.pop_back_val();
        if (current == caller) return true;
        if (!visited.insert(current).second) continue;
        auto targets = calls.find(current);
        if (targets != calls.end())
            for (auto target : targets->second) work.push_back(target);
    }
    return false;
}

void keepWrappersAroundLargeBodies(const CallCounts &counts, const DirectCalls &calls,
                                   const llvm::DenseMap<Operation *, Operation *> &callers,
                                   const llvm::DenseSet<Operation *> &singleUse,
                                   llvm::DenseSet<Operation *> &kept) {
    SmallVector<Operation *> wrappers;
    for (auto *body : singleUse) {
        if (kept.contains(body) || !cast<func::FuncOp>(body).isPrivate()) continue;
        auto *wrapper = callers.lookup(body);
        if (counts.lookup(wrapper) != 1 || kept.contains(wrapper) || singleUse.contains(wrapper)) continue;
        auto *caller = callers.lookup(wrapper);
        auto function = cast<func::FuncOp>(wrapper);
        unsigned wrapperOperations = 0;
        bool hasTsnetOperation = false;
        if (function.walk([&](Operation *op) {
                hasTsnetOperation |= isa_and_nonnull<tsnet::Dialect>(op->getDialect());
                return ++wrapperOperations >= largeBody / 4 ? WalkResult::interrupt() : WalkResult::advance();
            }).wasInterrupted() || !hasTsnetOperation) continue;
        unsigned operations = 0;
        if (!caller->walk([&](Operation *) {
                return ++operations >= largeBody / 4 ? WalkResult::interrupt() : WalkResult::advance();
            }).wasInterrupted()) continue;
        if (callsBackInto(function, caller, calls) || callsBackInto(cast<func::FuncOp>(body), wrapper, calls)) continue;
        wrappers.push_back(wrapper);
    }
    // Let the large body specialize inside its wrapper. Growing the outer
    // method as well can make the CLR JIT skip optimizing the resulting body.
    kept.insert(wrappers.begin(), wrappers.end());
}

void keepRepeatedBodies(const CallCounts &counts, const DirectCalls &calls,
                        const llvm::DenseSet<Operation *> &shared, llvm::DenseSet<Operation *> &kept) {
    for (auto *caller : shared) {
        auto targets = calls.find(caller);
        if (targets == calls.end()) continue;
        CallCounts localCounts;
        for (auto callee : targets->second) ++localCounts[callee];
        for (auto [target, sites] : localCounts) {
            auto callee = cast<func::FuncOp>(target);
            if (sites < 2 || sites != counts.lookup(target) || kept.contains(target) || !callee.isPrivate()) continue;
            unsigned operations = 0;
            bool hasTsnetOperation = false;
            bool largeEnough = callee.walk([&](Operation *op) {
                if (operations < largeBody / 2) ++operations;
                hasTsnetOperation |= isa_and_nonnull<tsnet::Dialect>(op->getDialect());
                return operations >= largeBody / 2 && hasTsnetOperation ? WalkResult::interrupt() : WalkResult::advance();
            }).wasInterrupted();
            // The marker affects the entire callee. Keep it separate only
            // when all direct sites contribute to duplication in this caller.
            if (largeEnough && !callsBackInto(callee, caller, calls)) kept.insert(callee);
        }
    }
}

void keepVoidLoops(ModuleOp module, const CallCounts &counts, const DirectCalls &calls,
                   const llvm::DenseMap<Operation *, Operation *> &callers,
                   llvm::DenseSet<Operation *> &kept) {
    for (auto function : module.getOps<func::FuncOp>()) {
        if (!function.isPrivate() || function.isExternal() || function.getFunctionType().getNumResults() != 0 ||
            counts.lookup(function) != 1 || kept.contains(function)) continue;
        auto *caller = callers.lookup(function);
        unsigned size = 0;
        if (!caller->walk([&](Operation *) {
                return ++size >= largeBody / 2 ? WalkResult::interrupt() : WalkResult::advance();
            }).wasInterrupted()) continue;

        bool hasTsnetOperation = false;
        if (function.walk([&](Operation *op) {
                hasTsnetOperation |= isa_and_nonnull<tsnet::Dialect>(op->getDialect());
                return isa<tsnet::ProvenStringOp, tsnet::ProvenNumberOp>(op)
                    ? WalkResult::interrupt() : WalkResult::advance();
            }).wasInterrupted() || !hasTsnetOperation || callsBackInto(function, caller, calls)) continue;
        DominanceInfo dominance(function);
        bool hasLoop = llvm::any_of(function.getBody(), [&](Block &block) {
            return llvm::any_of(block.getSuccessors(), [&](Block *next) { return dominance.dominates(next, &block); });
        });
        // One call per loop invocation lets the CLR optimize the loop even
        // when the surrounding method would be too large for the JIT.
        if (hasLoop) kept.insert(function);
    }
}

bool keepWithinExpansionBudget(ModuleOp module, const CallCounts &counts, const DirectCalls &calls,
                               llvm::DenseSet<Operation *> &kept) {
    constexpr unsigned budget = largeBody * 4;
    constexpr unsigned maximumCost = budget * 4;
    llvm::DenseMap<Operation *, unsigned> bodySizes, expandedSizes;
    llvm::SmallPtrSet<Operation *, 16> expanding;
    for (auto function : module.getOps<func::FuncOp>()) {
        if (function.isExternal()) continue;
        unsigned size = 0;
        function.walk([&](Operation *) {
            return ++size >= maximumCost ? WalkResult::interrupt() : WalkResult::advance();
        });
        bodySizes[function] = size;
    }

    auto expandedSize = [&](auto &&self, Operation *function, unsigned depth) -> unsigned {
        if (depth == 0) return maximumCost;
        auto cached = expandedSizes.find(function);
        if (cached != expandedSizes.end()) return cached->second;
        // Recursive calls cannot expand back into the active body.
        if (!expanding.insert(function).second) return 0;
        unsigned size = bodySizes.lookup(function);
        if (auto targets = calls.find(function); targets != calls.end()) {
            for (auto target : targets->second) {
                if (kept.contains(target)) continue;
                size = std::min(maximumCost, size + self(self, target, depth - 1));
                if (size == maximumCost) break;
            }
        }
        expanding.erase(function);
        expandedSizes[function] = size;
        return size;
    };

    for (auto function : module.getOps<func::FuncOp>())
        if (!function.isExternal()) expandedSize(expandedSize, function, 64);

    bool changed = false;
    for (auto caller : module.getOps<func::FuncOp>()) {
        auto targets = calls.find(caller);
        if (targets == calls.end()) continue;

        uint64_t projectedSize = bodySizes.lookup(caller);
        CallCounts sitesByTarget;
        for (auto target : targets->second) {
            if (kept.contains(target)) continue;
            projectedSize += expandedSizes.lookup(target);
            ++sitesByTarget[target];
        }
        if (projectedSize <= budget) continue;

        SmallVector<std::pair<func::FuncOp, uint64_t>> candidates;
        for (auto [target, sites] : sitesByTarget) {
            auto callee = cast<func::FuncOp>(target);
            uint64_t saving = uint64_t(sites) * expandedSizes.lookup(target);
            if (sites < 2 || sites != counts.lookup(target) || saving < largeBody / 2 ||
                callsBackInto(callee, caller, calls)) continue;
            // The tsnet dialect enforces keep_call when a body contains one of its operations.
            if (!callee.walk([](Operation *op) {
                    return isa_and_nonnull<tsnet::Dialect>(op->getDialect())
                        ? WalkResult::interrupt() : WalkResult::advance();
                }).wasInterrupted()) continue;
            candidates.emplace_back(callee, saving);
        }
        llvm::sort(candidates, [](auto left, auto right) {
            if (left.second != right.second) return left.second > right.second;
            return left.first.getSymName() < right.first.getSymName();
        });
        for (auto [callee, saving] : candidates) {
            kept.insert(callee);
            changed = true;
            projectedSize -= saving;
            if (projectedSize <= budget) break;
        }
    }
    return changed;
}
struct InlineTyped final : PassWrapper<InlineTyped, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(InlineTyped)
    InlineTyped() = default;
    InlineTyped(const InlineTyped &other) : PassWrapper(other) {}
    Option<std::string> inlineFunction{*this, "inline-function",
        llvm::cl::desc("Inline one otherwise retained function named by its hexadecimal symbol")};
    Option<unsigned> inliningThreshold{*this, "inlining-threshold",
        llvm::cl::desc("Maximum callee size as a percentage of the caller size"), llvm::cl::init(-1U)};
    Option<bool> fullInlining{*this, "full-inlining",
        llvm::cl::desc("Relax size limits outside large or branching recursive groups"), llvm::cl::init(false)};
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
        if (fullInlining) {
            inlineCalls(module, calls, -1U);
            return;
        }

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
        keepRepeatedBodies(counts, calls, shared, kept);
        keepWrappersAroundLargeBodies(counts, calls, callers, singleUse, kept);
        keepVoidLoops(module, counts, calls, callers, kept);
        bool budgetApplied = inliningThreshold.getValue() != -1U && keepWithinExpansionBudget(module, counts, calls, kept);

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

        unsigned threshold = -1U;
        if (inliningThreshold.getValue() != -1U) {
            bool hasLargeCallee = llvm::any_of(counts, [](const auto &entry) {
                unsigned operations = 0;
                return entry.first->walk([&](Operation *) {
                    return ++operations >= largeBody ? WalkResult::interrupt() : WalkResult::advance();
                }).wasInterrupted();
            });
            if (hasLargeCallee)
                threshold = inliningThreshold.getValue();
            else if (!budgetApplied)
                module->setAttr("tsnet.skipped_inlining_limit", UnitAttr::get(&getContext()));
        }
        inlineCalls(module, calls, threshold);
        for (auto function : module.getOps<func::FuncOp>()) function->removeAttr(tsnet::keepCallAttr);
    }

    void inlineCalls(ModuleOp module, const DirectCalls &calls, unsigned threshold) {
        auto &graph = getAnalysis<CallGraph>();
        auto recursive = recursiveTargetsToKeep(graph, calls);
        if (recursive.empty()) {
            OpPassManager inliner(ModuleOp::getOperationName());
            std::string pipeline = "inline{default-pipeline=\"canonicalize{top-down=false}\"";
            if (threshold != -1U) pipeline += " inlining-threshold=" + std::to_string(threshold);
            pipeline += '}';
            if (failed(parsePassPipeline(pipeline, inliner)) || failed(runPipeline(inliner, module)))
                signalPassFailure();
            return;
        }

        InlinerConfig config([](OpPassManager &pipeline) {
            GreedyRewriteConfig rewrite;
            rewrite.useTopDownTraversal = false;
            pipeline.addPass(createCanonicalizerPass(rewrite));
        }, inliningIterations);
        auto count = [](Region &region) {
            uint64_t size = 0;
            region.walk([&](Operation *) { ++size; });
            return size;
        };
        Inliner inliner(module, graph, *this, getAnalysisManager(),
            [this](Pass &, OpPassManager &pipeline, Operation *target) { return runPipeline(pipeline, target); },
            config,
            [&](const Inliner::ResolvedCall &call) {
                if (recursive.contains(call.targetNode) || threshold == 0) return false;
                if (threshold == -1U) return true;
                auto callerSize = count(*call.sourceNode->getCallableRegion());
                return callerSize == 0 ||
                    count(*call.targetNode->getCallableRegion()) * 100 / callerSize <= threshold;
            });
        if (failed(inliner.doInlining())) signalPassFailure();
    }
};
}

void registerInlineTyped() { mlir::PassRegistration<InlineTyped>(); }

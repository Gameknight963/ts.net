#include "static_storage.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/StringMap.h"
#include "llvm/ADT/StringSet.h"

namespace {
using namespace mlir;

struct ReuseStaticReads final : PassWrapper<ReuseStaticReads, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ReuseStaticReads)
    StringRef getArgument() const override { return "tsnet-reuse-static-reads"; }
    StringRef getDescription() const override { return "Reuse dominated reads of unchanged module bindings"; }

    void runOnOperation() override {
        auto module = getOperation();
        llvm::StringSet<> changing;
        module.walk([&](Operation *operation) {
            if (!isa<tsnet::StaticWriteOp, tsnet::StaticInitializeOp,
                     tsnet::StaticResetOp, tsnet::StaticMarkOp>(operation)) return;
            auto slot = operation->getAttrOfType<StringAttr>("slot");
            if (!slot) return;
            if (isa<tsnet::StaticWriteOp>(operation)) {
                changing.insert(slot.getValue());
                return;
            }
            auto function = operation->getParentOfType<func::FuncOp>();
            if (!function || (function.getSymName() != "__tsnet_initialize" &&
                              function.getSymName() != "__tsnet_body"))
                changing.insert(slot.getValue());
        });

        for (auto function : module.getOps<func::FuncOp>()) {
            if (function.isExternal() || function.getSymName() == "__tsnet_initialize" ||
                function.getSymName() == "__tsnet_body") continue;
            DominanceInfo dominance(function);
            llvm::StringMap<llvm::SmallVector<tsnet::StaticReadOp>> priorReads;
            llvm::SmallVector<tsnet::StaticReadOp> reads;
            function.walk([&](tsnet::StaticReadOp read) { reads.push_back(read); });
            for (auto read : reads) {
                auto slot = read->getAttrOfType<StringAttr>("slot");
                if (!slot || changing.contains(slot.getValue())) continue;
                auto &prior = priorReads[slot.getValue()];
                auto found = llvm::find_if(prior, [&](tsnet::StaticReadOp earlier) {
                    return earlier->getResult(0).getType() == read->getResult(0).getType() &&
                           dominance.dominates(earlier.getOperation(), read.getOperation());
                });
                if (found == prior.end()) {
                    prior.push_back(read);
                    continue;
                }
                read->getResult(0).replaceAllUsesWith((*found)->getResult(0));
                read.erase();
            }
        }
    }
};
} // namespace

void registerReuseStaticReads() { mlir::PassRegistration<ReuseStaticReads>(); }

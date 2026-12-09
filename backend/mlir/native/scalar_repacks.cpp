#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"

namespace {
using namespace mlir;

template<typename Payload, typename Defined>
Value unpackedSource(Operation *pack) {
    auto payload = pack->getOperand(0).getDefiningOp<Payload>();
    auto defined = pack->getOperand(1).getDefiningOp<Defined>();
    if (!payload || !defined || payload->getOperand(0) != defined->getOperand(0)) return {};
    return payload->getOperand(0);
}

struct RemoveScalarRepacks final : PassWrapper<RemoveScalarRepacks, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RemoveScalarRepacks)
    StringRef getArgument() const override { return "tsnet-remove-scalar-repacks"; }
    StringRef getDescription() const override { return "Simplify optional scalar packing and projection"; }

    void runOnOperation() override {
        // Leave CFG simplification and dead projections to the canonicalizer.
        bool changed;
        do {
            changed = false;
            getOperation().walk([&](Operation *op) {
                if (auto select = dyn_cast<arith::SelectOp>(op)) {
                    auto payload = select.getTrueValue().getDefiningOp<tsnet::NumberPayloadOp>();
                    auto pack = payload ? payload->getOperand(0).getDefiningOp<tsnet::NumberPackOp>()
                                        : tsnet::NumberPackOp{};
                    // The true arm only observes a number packed as present.
                    if (pack && pack->getOperand(1) == select.getCondition()) {
                        select.getTrueValueMutable().set(pack->getOperand(0));
                        changed = true;
                    }
                    return;
                }
                Value source;
                if (isa<tsnet::NumberPackOp>(op))
                    source = unpackedSource<tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op);
                else if (isa<tsnet::BooleanPackOp>(op))
                    source = unpackedSource<tsnet::BooleanPayloadOp, tsnet::BooleanDefinedOp>(op);
                else if (isa<tsnet::StringPackOp>(op))
                    source = unpackedSource<tsnet::StringPayloadOp, tsnet::StringDefinedOp>(op);
                if (!source) return;
                op->getResult(0).replaceAllUsesWith(source);
                op->erase();
                changed = true;
            });
        } while (changed);
    }
};

struct DropUnusedStringProofs final : PassWrapper<DropUnusedStringProofs, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(DropUnusedStringProofs)
    StringRef getArgument() const override { return "tsnet-drop-unused-string-proofs"; }
    StringRef getDescription() const override { return "Remove unused executable methods with unresolved string proofs"; }

    void runOnOperation() override {
        auto module = getOperation();
        for (auto function : llvm::make_early_inc_range(module.getOps<func::FuncOp>())) {
            auto name = function.getSymName();
            if (name == "__tsnet_body" || name == "__tsnet_initialize" || function.isExternal())
                continue;
            if (!function.walk([](tsnet::ProvenStringOp) {
                    return WalkResult::interrupt();
                }).wasInterrupted())
                continue;

            // Inlining may discharge the proof at every call site. Drop the
            // original body only if no calls, delegates, or other uses remain.
            if (SymbolTable::symbolKnownUseEmpty(function, module))
                function.erase();
        }
    }
};
} // namespace

void registerRemoveScalarRepacks() { mlir::PassRegistration<RemoveScalarRepacks>(); }
void registerDropUnusedStringProofs() { mlir::PassRegistration<DropUnusedStringProofs>(); }

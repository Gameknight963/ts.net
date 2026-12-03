#include "tsnet_dialect.h"
#include "mlir/IR/BuiltinOps.h"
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
    StringRef getDescription() const override { return "Reuse optional numbers and booleans that are packed again unchanged"; }

    void runOnOperation() override {
        // Only remove packs here. Leave CFG simplification and dead projections
        // to the following canonicalizer.
        bool changed;
        do {
            changed = false;
            getOperation().walk([&](Operation *op) {
                Value source;
                if (isa<tsnet::NumberPackOp>(op))
                    source = unpackedSource<tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op);
                else if (isa<tsnet::BooleanPackOp>(op))
                    source = unpackedSource<tsnet::BooleanPayloadOp, tsnet::BooleanDefinedOp>(op);
                if (!source) return;
                op->getResult(0).replaceAllUsesWith(source);
                op->erase();
                changed = true;
            });
        } while (changed);
    }
};
} // namespace

void registerRemoveScalarRepacks() { mlir::PassRegistration<RemoveScalarRepacks>(); }

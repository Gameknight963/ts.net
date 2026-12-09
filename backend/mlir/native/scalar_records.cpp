#include "clr_records.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/ADT/STLExtras.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/Pass/Pass.h"

namespace {
using namespace mlir;

void scalarizeRecord(tsnet::ClrRecordNewOp allocation) {
    SmallVector<Operation *> accesses;
    for (auto &use : allocation->getResult(0).getUses()) {
        auto *op = use.getOwner();
        if (use.getOperandNumber() != 0 || op->getBlock() != allocation->getBlock() ||
            !isa<tsnet::ClrRecordReadOp, tsnet::ClrRecordWriteOp>(op))
            return;
        accesses.push_back(op);
    }
    llvm::sort(accesses, [](Operation *left, Operation *right) { return left->isBeforeInBlock(right); });

    llvm::DenseMap<StringAttr, Value> fields;
    for (auto *op : accesses) {
        auto field = op->getAttrOfType<StringAttr>("field");
        if (isa<tsnet::ClrRecordWriteOp>(op)) fields[field] = op->getOperand(1);
        else {
            auto value = fields.lookup(field);
            if (!value || value.getType() != op->getResult(0).getType()) return;
        }
    }

    // Revisit the operands after replacing earlier reads, since a write may
    // use the result of a read on this same record.
    fields.clear();
    for (auto *op : accesses) {
        auto field = op->getAttrOfType<StringAttr>("field");
        if (isa<tsnet::ClrRecordWriteOp>(op)) fields[field] = op->getOperand(1);
        else op->getResult(0).replaceAllUsesWith(fields.lookup(field));
        op->erase();
    }
    allocation.erase();
}

struct ScalarRecords final : PassWrapper<ScalarRecords, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ScalarRecords)
    StringRef getArgument() const override { return "tsnet-scalar-records"; }
    StringRef getDescription() const override { return "Eliminate nonescaping CLR records with local field accesses"; }

    void runOnOperation() override {
        SmallVector<tsnet::ClrRecordNewOp> allocations;
        getOperation().walk([&](tsnet::ClrRecordNewOp allocation) { allocations.push_back(allocation); });
        for (auto allocation : allocations) scalarizeRecord(allocation);
    }
};
}

void registerScalarRecords() { mlir::PassRegistration<ScalarRecords>(); }

#include "clr_records.h"
#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/IR/Dominance.h"
#include "llvm/ADT/DenseSet.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/ADT/STLExtras.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/Pass/Pass.h"

namespace {
using namespace mlir;

bool sameRecordOnEveryEdge(BlockArgument argument, const llvm::DenseSet<Value> &aliases,
                           DominanceInfo &dominance) {
    Block *destination = argument.getOwner();
    for (Block *source : destination->getPredecessors()) {
        auto *terminator = source->getTerminator();
        if (!isa<cf::BranchOp, cf::CondBranchOp>(terminator) || dominance.dominates(destination, source))
            return false;
        auto branch = cast<BranchOpInterface>(terminator);
        for (unsigned i = 0; i < terminator->getNumSuccessors(); ++i) {
            if (terminator->getSuccessor(i) != destination) continue;
            auto inputs = branch.getSuccessorOperands(i);
            unsigned index = argument.getArgNumber();
            if (index >= inputs.size() || inputs.isOperandProduced(index) || !aliases.contains(inputs[index]))
                return false;
        }
    }
    return true;
}

void forwardRecordFields(tsnet::ClrRecordNewOp allocation, DominanceInfo &dominance) {
    Value fresh = allocation->getResult(0);
    llvm::DenseSet<Value> aliases{fresh};
    SmallVector<Value> work{fresh};
    llvm::DenseSet<BlockArgument> joins;
    SmallVector<tsnet::ClrRecordReadOp> reads;
    llvm::DenseMap<StringAttr, Operation *> writes;
    while (true) {
        while (!work.empty()) {
            for (auto &use : work.pop_back_val().getUses()) {
                auto *op = use.getOwner();
                if (op->getParentRegion() != allocation->getParentRegion()) return;
                if (isa<tsnet::ClrRecordEqualOp>(op)) continue;
                if (isa<cf::BranchOp, cf::CondBranchOp>(op)) {
                    auto target = cast<BranchOpInterface>(op).getSuccessorBlockArgument(use.getOperandNumber());
                    if (!target || !dominance.dominates(allocation->getBlock(), target->getOwner())) return;
                    if (!aliases.contains(*target)) joins.insert(*target);
                    continue;
                }
                if (use.getOperandNumber() != 0) return;
                if (auto read = dyn_cast<tsnet::ClrRecordReadOp>(op))
                    reads.push_back(read);
                else if (isa<tsnet::ClrRecordWriteOp>(op)) {
                    auto field = op->getAttrOfType<StringAttr>("field");
                    auto [entry, single] = writes.try_emplace(field, op);
                    if (!single) entry->second = nullptr;
                } else return;
            }
        }
        if (joins.empty()) break;
        for (auto argument : joins)
            if (sameRecordOnEveryEdge(argument, aliases, dominance)) {
                aliases.insert(argument);
                work.push_back(argument);
            }
        if (work.empty()) return;
        for (Value alias : work) joins.erase(cast<BlockArgument>(alias));
    }

    for (auto read : reads) {
        if (!dominance.properlyDominates(allocation.getOperation(), read.getOperation())) continue;
        Value result = read->getResult(0);
        Value replacement;
        auto field = read->getAttrOfType<StringAttr>("field");
        if (auto entry = writes.find(field); entry != writes.end()) {
            if (!entry->second || !dominance.properlyDominates(entry->second, read.getOperation())) continue;
            replacement = entry->second->getOperand(1);
        } else {
            OpBuilder builder(read);
            if (result.getType().isF64())
                replacement = builder.create<arith::ConstantFloatOp>(read.getLoc(), APFloat(0.0), builder.getF64Type());
            else if (isa<tsnet::NumberType>(result.getType())) {
                Value payload = builder.create<arith::ConstantFloatOp>(read.getLoc(), APFloat(0.0), builder.getF64Type());
                Value absent = builder.create<arith::ConstantIntOp>(read.getLoc(), 0, 1);
                OperationState pack(read.getLoc(), tsnet::NumberPackOp::getOperationName());
                pack.addOperands({payload, absent});
                pack.addTypes(result.getType());
                replacement = builder.create(pack)->getResult(0);
            } else continue;
        }
        if (replacement.getType() != result.getType()) continue;
        result.replaceAllUsesWith(replacement);
        read.erase();
    }
}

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
        DominanceInfo dominance;
        for (auto allocation : allocations) {
            forwardRecordFields(allocation, dominance);
            scalarizeRecord(allocation);
        }
    }
};
}

void registerScalarRecords() { mlir::PassRegistration<ScalarRecords>(); }

#include "clr_records.h"
#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/MemRef/IR/MemRef.h"
#include "mlir/IR/Dominance.h"
#include "mlir/Interfaces/DataLayoutInterfaces.h"
#include "mlir/Transforms/Mem2Reg.h"
#include "llvm/ADT/DenseSet.h"
#include "llvm/ADT/MapVector.h"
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

struct FieldAccesses {
    SmallVector<tsnet::ClrRecordReadOp, 2> reads;
    SmallVector<tsnet::ClrRecordWriteOp, 2> writes;
};

using Slots = SmallVectorImpl<PromotableAllocationOpInterface>;

Value newFieldSlot(OpBuilder &builder, Location loc, Value index, Value initial, Slots &slots) {
    OperationState state(loc, tsnet::LocalOp::getOperationName());
    state.addTypes(MemRefType::get({1}, initial.getType()));
    auto *allocation = builder.create(state);
    slots.push_back(cast<PromotableAllocationOpInterface>(allocation));
    Value slot = allocation->getResult(0);
    builder.create<memref::StoreOp>(loc, initial, slot, ValueRange{index});
    return slot;
}

void promoteField(tsnet::ClrRecordNewOp record, const FieldAccesses &field, Slots &slots) {
    if (field.reads.empty()) return;
    Type type = field.reads.front()->getResult(0).getType();
    bool optional = isa<tsnet::NumberType>(type);
    if (!type.isF64() && !optional) return;

    OpBuilder builder(record);
    const auto loc = record.getLoc();
    Value index = builder.create<arith::ConstantIndexOp>(loc, 0);
    Value zero = builder.create<arith::ConstantFloatOp>(loc, APFloat(0.0), builder.getF64Type());
    // A record made inside a loop resets these slots on every allocation.
    Value payloadSlot = newFieldSlot(builder, loc, index, zero, slots);
    Value definedSlot;
    if (optional) {
        Value absent = builder.create<arith::ConstantIntOp>(loc, 0, 1);
        definedSlot = newFieldSlot(builder, loc, index, absent, slots);
    }

    for (auto write : field.writes) {
        builder.setInsertionPoint(write);
        auto writeLoc = write.getLoc();
        Value payload = write->getOperand(1);
        if (optional) {
            OperationState defined(writeLoc, tsnet::NumberDefinedOp::getOperationName());
            defined.addOperands(payload);
            defined.addTypes(builder.getI1Type());
            builder.create<memref::StoreOp>(writeLoc, builder.create(defined)->getResult(0), definedSlot, ValueRange{index});
            OperationState project(writeLoc, tsnet::NumberPayloadOp::getOperationName());
            project.addOperands(payload);
            project.addTypes(builder.getF64Type());
            payload = builder.create(project)->getResult(0);
        }
        builder.create<memref::StoreOp>(writeLoc, payload, payloadSlot, ValueRange{index});
        write.erase();
    }

    for (auto read : field.reads) {
        builder.setInsertionPoint(read);
        auto readLoc = read.getLoc();
        Value value = builder.create<memref::LoadOp>(readLoc, payloadSlot, ValueRange{index});
        if (optional) {
            Value defined = builder.create<memref::LoadOp>(readLoc, definedSlot, ValueRange{index});
            OperationState pack(readLoc, tsnet::NumberPackOp::getOperationName());
            pack.addOperands({value, defined});
            pack.addTypes(type);
            value = builder.create(pack)->getResult(0);
        }
        read->getResult(0).replaceAllUsesWith(value);
        read.erase();
    }
}

void promoteRecordFields(tsnet::ClrRecordNewOp allocation, DominanceInfo &dominance, Slots &slots) {
    Value fresh = allocation->getResult(0);
    llvm::DenseSet<Value> aliases{fresh};
    SmallVector<Value> work{fresh};
    llvm::DenseSet<BlockArgument> joins;
    llvm::MapVector<StringAttr, FieldAccesses> fields;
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
                if (use.getOperandNumber() != 0 || !dominance.properlyDominates(allocation.getOperation(), op)) return;
                auto field = op->getAttrOfType<StringAttr>("field");
                if (auto read = dyn_cast<tsnet::ClrRecordReadOp>(op))
                    fields[field].reads.push_back(read);
                else if (auto write = dyn_cast<tsnet::ClrRecordWriteOp>(op))
                    fields[field].writes.push_back(write);
                else return;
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

    for (auto &[name, field] : fields) promoteField(allocation, field, slots);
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

    void getDependentDialects(DialectRegistry &registry) const override {
        registry.insert<memref::MemRefDialect>();
    }

    void runOnOperation() override {
        SmallVector<tsnet::ClrRecordNewOp> allocations;
        getOperation().walk([&](tsnet::ClrRecordNewOp allocation) { allocations.push_back(allocation); });
        DominanceInfo dominance;
        SmallVector<PromotableAllocationOpInterface> slots;
        for (auto allocation : allocations) {
            promoteRecordFields(allocation, dominance, slots);
            scalarizeRecord(allocation);
        }
        if (slots.empty()) return;
        OpBuilder builder(&getContext());
        (void)tryToPromoteMemorySlots(slots, builder, DataLayout::closest(getOperation()), dominance);
    }
};
}

void registerScalarRecords() { mlir::PassRegistration<ScalarRecords>(); }

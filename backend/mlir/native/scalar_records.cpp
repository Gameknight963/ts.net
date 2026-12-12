#include "clr_records.h"
#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/Dialect/MemRef/IR/MemRef.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Interfaces/DataLayoutInterfaces.h"
#include "mlir/Transforms/Mem2Reg.h"
#include "llvm/ADT/DenseSet.h"
#include "llvm/ADT/MapVector.h"
#include "llvm/ADT/SmallPtrSet.h"
#include "llvm/ADT/SmallVector.h"
#include "llvm/ADT/StringMap.h"
#include "llvm/ADT/STLExtras.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/Pass/Pass.h"
#include <cmath>
#include <limits>
#include <optional>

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

// Merging writes or callers keeps the least precise of their facts.
enum class NumberFact { Absent, Index, Unknown };
using NumberFields = llvm::SmallDenseMap<StringAttr, NumberFact, 4>;

NumberFact numberFact(Value number, ModuleOp module) {
    auto pack = number.getDefiningOp<tsnet::NumberPackOp>();
    if (!pack) return NumberFact::Unknown;
    IntegerAttr present;
    if (matchPattern(pack->getOperand(1), m_Constant(&present)) && present.getValue().isZero())
        return NumberFact::Absent;
    Value payload = pack->getOperand(0);
    FloatAttr literal;
    if (matchPattern(payload, m_Constant(&literal))) {
        double value = literal.getValueAsDouble();
        if (!std::signbit(value) && value <= std::numeric_limits<int32_t>::max() && value == std::trunc(value))
            return NumberFact::Index;
    }
    auto call = payload.getDefiningOp<func::CallOp>();
    if (!call || call.getNumOperands() != 1) return NumberFact::Unknown;
    auto name = call.getCallee();
    Type input = call.getOperand(0).getType();
    if (!(name == "__tsnet_uint8_array_length" && isa<tsnet::Uint8ArrayType>(input)) &&
        !(name == "__tsnet_byte_view_length" && isa<tsnet::ByteViewType>(input)))
        return NumberFact::Unknown;
    auto function = module.lookupSymbol<func::FuncOp>(name);
    return function && function.isExternal() && function.isPrivate() &&
        SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(call, call.getCalleeAttr()) == function
        ? NumberFact::Index : NumberFact::Unknown;
}

// No alias backedges or different origins at a join. Repeating a call on
// the same record is checked separately because its callee can mutate it.
tsnet::ClrRecordNewOp freshOrigin(Value value, unsigned &remaining) {
    if (remaining == 0) return {};
    --remaining;
    if (auto allocation = value.getDefiningOp<tsnet::ClrRecordNewOp>()) return allocation;
    auto argument = dyn_cast<BlockArgument>(value);
    if (!argument || argument.getOwner()->isEntryBlock()) return {};
    Block *block = argument.getOwner();
    tsnet::ClrRecordNewOp origin;
    for (Block *predecessor : block->getPredecessors()) {
        auto edge = dyn_cast<BranchOpInterface>(predecessor->getTerminator());
        if (!edge || !isa<cf::BranchOp, cf::CondBranchOp>(edge.getOperation())) return {};
        for (unsigned successor = 0; successor < edge->getNumSuccessors(); ++successor) {
            if (edge->getSuccessor(successor) != block) continue;
            auto inputs = edge.getSuccessorOperands(successor);
            unsigned index = argument.getArgNumber();
            if (index >= inputs.size() || inputs.isOperandProduced(index)) return {};
            auto incoming = freshOrigin(inputs[index], remaining);
            if (!incoming || (origin && origin != incoming)) return {};
            origin = incoming;
        }
    }
    return origin;
}

bool reachesAfter(Block *start, Block *target, Block *stop = nullptr) {
    SmallVector<Block *> pending(start->getSuccessors());
    llvm::SmallDenseSet<Block *, 16> visited;
    while (!pending.empty()) {
        auto *block = pending.pop_back_val();
        if (block == stop || !visited.insert(block).second) continue;
        if (block == target) return true;
        llvm::append_range(pending, block->getSuccessors());
    }
    return false;
}

std::optional<NumberFields> freshArgumentFields(func::CallOp call, unsigned index, ModuleOp module,
                                                DominanceInfo &dominance) {
    unsigned remaining = 128;
    auto allocation = freshOrigin(call.getOperand(index), remaining);
    if (!allocation || allocation->getParentRegion() != call->getParentRegion() ||
        !dominance.properlyDominates(allocation.getOperation(), call.getOperation()) ||
        reachesAfter(call->getBlock(), call->getBlock(), allocation->getBlock())) return {};

    NumberFields fields;
    llvm::SmallDenseSet<Value, 8> seen;
    SmallVector<Value> pending{allocation->getResult(0)};
    while (!pending.empty()) {
        Value alias = pending.pop_back_val();
        if (!seen.insert(alias).second) continue;
        for (auto &use : alias.getUses()) {
            auto *op = use.getOwner();
            if (op->getParentRegion() != call->getParentRegion()) return {};
            unsigned operand = use.getOperandNumber();
            if ((op == call.getOperation() && operand == index) || isa<tsnet::ClrRecordEqualOp>(op))
                continue;
            if (isa<cf::BranchOp, cf::CondBranchOp>(op)) {
                auto next = cast<BranchOpInterface>(op).getSuccessorBlockArgument(operand);
                if (!next || freshOrigin(*next, remaining) != allocation) return {};
                pending.push_back(*next);
                continue;
            }
            if (operand != 0) return {};
            if (isa<tsnet::ClrRecordReadOp>(op)) continue;
            if (!isa<tsnet::ClrRecordWriteOp>(op)) return {};
            Value value = op->getOperand(1);
            if (!isa<tsnet::NumberType>(value.getType())) continue;
            auto &fact = fields[op->getAttrOfType<StringAttr>("field")];
            fact = std::max(fact, numberFact(value, module));
        }
    }
    return fields;
}

void exposeNumberFact(tsnet::ClrRecordReadOp read, NumberFact fact) {
    if (fact == NumberFact::Unknown) return;
    OpBuilder builder(read);
    auto loc = read.getLoc();
    Value original = read->getResult(0);
    Value payload, defined;
    llvm::SmallPtrSet<Operation *, 2> projections;
    if (fact == NumberFact::Absent) {
        payload = builder.create<arith::ConstantFloatOp>(loc, APFloat(0.0), builder.getF64Type());
        defined = builder.create<arith::ConstantIntOp>(loc, 0, 1);
    } else {
        builder.setInsertionPointAfter(read);
        OperationState projection(loc, tsnet::NumberPayloadOp::getOperationName());
        projection.addOperands(original);
        projection.addTypes(builder.getF64Type());
        auto *project = builder.create(projection);
        // Every payload, including the absent payload +0, fits in a signed
        // int32 and keeps its value and sign through the conversion.
        Value index = builder.create<arith::FPToSIOp>(loc, builder.getI32Type(), project->getResult(0));
        payload = builder.create<arith::UIToFPOp>(loc, builder.getF64Type(), index);
        OperationState presence(loc, tsnet::NumberDefinedOp::getOperationName());
        presence.addOperands(original);
        presence.addTypes(builder.getI1Type());
        auto *isPresent = builder.create(presence);
        defined = isPresent->getResult(0);
        projections.insert(project);
        projections.insert(isPresent);
    }
    OperationState pack(loc, tsnet::NumberPackOp::getOperationName());
    pack.addOperands({payload, defined});
    pack.addTypes(original.getType());
    original.replaceAllUsesExcept(builder.create(pack)->getResult(0), projections);
    if (fact == NumberFact::Absent) read.erase();
}

void simplifyFreshRecordArguments(ModuleOp module) {
    SmallVector<func::FuncOp> candidates;
    for (auto function : module.getOps<func::FuncOp>())
        if (function.isPrivate() && !function.isExternal() &&
            llvm::any_of(function.getArgumentTypes(), [](Type t) { return isa<tsnet::ClrRecordType>(t); }))
            candidates.push_back(function);
    if (candidates.empty()) return;

    auto uses = SymbolTable::getSymbolUses(&module.getBodyRegion());
    if (!uses) return;
    llvm::StringMap<SmallVector<Operation *, 2>> users;
    for (const auto &use : *uses)
        users[use.getSymbolRef().getRootReference().getValue()].push_back(use.getUser());
    DominanceInfo dominance;

    for (auto function : candidates) {
        auto found = users.find(function.getSymName());
        if (found == users.end()) continue;
        SmallVector<func::CallOp> calls;
        for (auto *user : found->second) {
            auto call = dyn_cast<func::CallOp>(user);
            if (!call || call.getCallee() != function.getSymName() ||
                call->getParentOfType<func::FuncOp>() == function ||
                SymbolTable::lookupNearestSymbolFrom<func::FuncOp>(call, call.getCalleeAttr()) != function)
                break;
            calls.push_back(call);
        }
        if (calls.size() != found->second.size()) continue;
        for (auto parameter : function.getArguments()) {
            auto type = dyn_cast<tsnet::ClrRecordType>(parameter.getType());
            if (!type || !llvm::all_of(type.getFields(), [](NamedAttribute field) {
                    auto attr = dyn_cast<TypeAttr>(field.getValue());
                    if (!attr) return false;
                    Type t = attr.getValue();
                    return t.isF64() || t.isSignlessInteger(1) ||
                        isa<tsnet::NumberType, tsnet::OptionalBooleanType, tsnet::StringType,
                            tsnet::Uint8ArrayType, tsnet::Uint16ArrayType, tsnet::Int32ArrayType>(t);
                })) continue;
            SmallVector<tsnet::ClrRecordReadOp> reads;
            SmallVector<tsnet::ClrRecordWriteOp> writes;
            if (!llvm::all_of(parameter.getUses(), [&](OpOperand &use) {
                    auto *op = use.getOwner();
                    if (op->getParentRegion() != &function.getBody()) return false;
                    if (isa<tsnet::ClrRecordEqualOp>(op)) return true;
                    if (use.getOperandNumber() != 0) return false;
                    if (auto read = dyn_cast<tsnet::ClrRecordReadOp>(op)) {
                        if (isa<tsnet::NumberType>(read->getResult(0).getType())) reads.push_back(read);
                        return true;
                    }
                    if (auto write = dyn_cast<tsnet::ClrRecordWriteOp>(op)) {
                        writes.push_back(write);
                        return true;
                    }
                    return false;
                }) || reads.empty()) continue;
            NumberFields fields;
            bool valid = llvm::all_of(calls, [&](func::CallOp call) {
                auto known = freshArgumentFields(call, parameter.getArgNumber(), module, dominance);
                if (!known) return false;
                for (const auto &[field, fact] : *known)
                    fields[field] = std::max(fields[field], fact);
                return true;
            });
            if (!valid) continue;
            for (auto read : reads) {
                auto field = read->getAttrOfType<StringAttr>("field");
                auto fact = fields.lookup(field);
                if (fact == NumberFact::Unknown || llvm::any_of(writes, [&](tsnet::ClrRecordWriteOp write) {
                        return write->getAttrOfType<StringAttr>("field") == field &&
                            ((write->getBlock() == read->getBlock() && write->isBeforeInBlock(read)) ||
                             reachesAfter(write->getBlock(), read->getBlock()));
                    })) continue;
                exposeNumberFact(read, fact);
            }
        }
    }
}

// An append-only list can publish a number field as always present when
// every appended record initializes it and neither the records nor the list
// can be mutated through an alias. Keep the field read (and its receiver check).
void simplifyListFieldPresence(tsnet::ClrListNewOp list, DominanceInfo &dominance) {
    SmallVector<tsnet::ClrListAppendOp> appends;
    SmallVector<tsnet::ClrRecordReadOp> reads;
    for (auto &use : list->getResult(0).getUses()) {
        auto *op = use.getOwner();
        if (use.getOperandNumber() != 0 || op->getParentRegion() != list->getParentRegion()) return;
        if (auto append = dyn_cast<tsnet::ClrListAppendOp>(op)) {
            appends.push_back(append);
        } else if (auto row = dyn_cast<tsnet::ClrListReadOp>(op)) {
            for (auto &rowUse : row->getResult(0).getUses()) {
                if (isa<tsnet::ClrRecordEqualOp>(rowUse.getOwner())) continue;
                auto read = dyn_cast<tsnet::ClrRecordReadOp>(rowUse.getOwner());
                if (!read || rowUse.getOperandNumber() != 0) return;
                if (isa<tsnet::NumberType>(read->getResult(0).getType())) reads.push_back(read);
            }
        } else if (!isa<tsnet::ClrListCountOp>(op)) {
            return;
        }
    }
    if (appends.empty() || reads.empty()) return;

    llvm::SmallDenseSet<StringAttr, 4> present;
    bool first = true;
    for (auto append : appends) {
        Value row = append->getOperand(1);
        auto allocation = row.getDefiningOp<tsnet::ClrRecordNewOp>();
        if (!allocation || allocation->getParentRegion() != list->getParentRegion()) return;

        llvm::SmallDenseSet<StringAttr, 4> initialized, mayBeAbsent;
        for (auto &use : row.getUses()) {
            auto *op = use.getOwner();
            if (op == append.getOperation() || isa<tsnet::ClrRecordEqualOp>(op)) continue;
            if (use.getOperandNumber() != 0) return;
            if (isa<tsnet::ClrRecordReadOp>(op)) continue;
            auto write = dyn_cast<tsnet::ClrRecordWriteOp>(op);
            if (!write || op->getParentRegion() != list->getParentRegion()) return;
            Value value = write->getOperand(1);
            if (!isa<tsnet::NumberType>(value.getType())) continue;

            auto field = write->getAttrOfType<StringAttr>("field");
            auto pack = value.getDefiningOp<tsnet::NumberPackOp>();
            if (!pack || !matchPattern(pack->getOperand(1), m_One()))
                mayBeAbsent.insert(field);
            else if (dominance.properlyDominates(op, append.getOperation()))
                initialized.insert(field);
        }
        for (auto field : mayBeAbsent) initialized.erase(field);
        if (first) {
            present = std::move(initialized);
            first = false;
        } else {
            SmallVector<StringAttr> lost;
            for (auto field : present)
                if (!initialized.contains(field)) lost.push_back(field);
            for (auto field : lost) present.erase(field);
        }
        if (present.empty()) return;
    }
    for (auto read : reads) {
        if (!present.contains(read->getAttrOfType<StringAttr>("field"))) continue;
        SmallVector<tsnet::NumberDefinedOp> projections;
        for (auto *user : read->getResult(0).getUsers())
            if (auto projection = dyn_cast<tsnet::NumberDefinedOp>(user)) projections.push_back(projection);
        for (auto projection : projections) {
            OpBuilder builder(projection);
            projection->getResult(0).replaceAllUsesWith(
                builder.create<arith::ConstantIntOp>(projection.getLoc(), 1, 1));
            projection.erase();
        }
    }
}

struct ScalarRecords final : PassWrapper<ScalarRecords, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ScalarRecords)
    StringRef getArgument() const override { return "tsnet-scalar-records"; }
    StringRef getDescription() const override { return "Eliminate nonescaping CLR records with local field accesses"; }

    void getDependentDialects(DialectRegistry &registry) const override {
        registry.insert<memref::MemRefDialect>();
    }

    void runOnOperation() override {
        simplifyFreshRecordArguments(getOperation());
        DominanceInfo dominance;
        getOperation().walk([&](tsnet::ClrListNewOp list) { simplifyListFieldPresence(list, dominance); });
        SmallVector<tsnet::ClrRecordNewOp> allocations;
        getOperation().walk([&](tsnet::ClrRecordNewOp allocation) { allocations.push_back(allocation); });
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

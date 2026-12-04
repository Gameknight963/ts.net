#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Dominance.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/SmallPtrSet.h"

namespace {
using namespace mlir;

constexpr llvm::StringLiteral allocateRecord = "__tsnet_object_fields";
constexpr llvm::StringLiteral allocateCopy = "__tsnet_object";
constexpr llvm::StringLiteral initializeField = "__tsnet_initialize_object_field";
constexpr llvm::StringLiteral spreadObject = "__tsnet_object_spread";
constexpr llvm::StringLiteral writeField = "__tsnet_index_set_number";
constexpr llvm::StringLiteral boxString = "__tsnet_box_string";
constexpr llvm::StringLiteral boxNumber = "__tsnet_box_number";
constexpr llvm::StringLiteral boxNullable = "__tsnet_box_nullable";

StringAttr stringConstant(Value value) {
    auto constant = value.getDefiningOp<tsnet::StringConstantOp>();
    return constant ? constant->getAttrOfType<StringAttr>("value") : StringAttr{};
}

struct Write {
    Operation *operation = nullptr;
    Value value;
};

struct Field {
    StringAttr name;
    Write initial;
    llvm::SmallVector<Write, 2> writes;
};

struct Read {
    Operation *operation;
    unsigned index;
};

using Reads = llvm::SmallVector<Read, 4>;
using Fields = llvm::SmallVector<Field, 4>;
using Boxes = llvm::SmallPtrSet<Operation *, 8>;
using Replacements = llvm::SmallVector<std::pair<Operation *, Value>>;

int fieldIndex(ArrayRef<Field> fields, StringAttr name) {
    if (!name) return -1;
    for (auto [index, field] : llvm::enumerate(fields))
        if (field.name == name) return static_cast<int>(index);
    return -1;
}

func::CallOp callNamed(Operation *operation, StringRef name, ModuleOp module) {
    auto call = dyn_cast_if_present<func::CallOp>(operation);
    return call && call.getCallee() == name &&
        call->getParentWithTrait<OpTrait::SymbolTable>() == module.getOperation() ? call : func::CallOp{};
}

bool addAccess(OpOperand &use, Fields &fields, Reads &reads, Boxes &boxes, ModuleOp module) {
    if (use.getOperandNumber() != 0) return false;
    auto *operation = use.getOwner();
    if (auto read = dyn_cast<tsnet::RecordNumberReadOp>(operation)) {
        int field = fieldIndex(fields, stringConstant(read->getOperand(1)));
        if (field < 0) return false;
        reads.push_back({operation, static_cast<unsigned>(field)});
        return true;
    }
    auto write = callNamed(operation, writeField, module);
    if (!write) return false;
    auto key = callNamed(write.getOperand(1).getDefiningOp(), boxString, module);
    if (!key) return false;
    int field = fieldIndex(fields, stringConstant(key.getOperand(0)));
    if (field < 0) return false;
    boxes.insert(key);
    fields[field].writes.push_back({operation, write.getOperand(2)});
    return true;
}

Value valueBefore(const Field &field, Operation *read) {
    if (field.writes.empty()) return field.initial.value;
    // An earlier write in this block replaces the field on every incoming edge.
    // Without one, a changed field could still hold a value from another iteration.
    Write latest;
    auto consider = [&](Write candidate) {
        if (candidate.operation->getBlock() == read->getBlock() &&
            candidate.operation->isBeforeInBlock(read) &&
            (!latest.operation || latest.operation->isBeforeInBlock(candidate.operation)))
            latest = candidate;
    };
    consider(field.initial);
    for (auto write : field.writes) consider(write);
    return latest.value;
}

bool planReads(ArrayRef<Field> fields, ArrayRef<Read> reads, Replacements &results) {
    for (auto read : reads) {
        Value value = valueBefore(fields[read.index], read.operation);
        if (!value) return false;
        results.emplace_back(read.operation, value);
    }
    return true;
}

void eraseWrites(ArrayRef<Field> fields, bool eraseInitializers) {
    for (auto &field : fields) {
        for (auto write : field.writes) write.operation->erase();
        if (eraseInitializers) field.initial.operation->erase();
    }
}

struct Copy {
    func::CallOp allocation;
    func::CallOp spread;
    Fields fields;
};

bool planCopy(func::CallOp spread, ArrayRef<Field> source, SmallVectorImpl<Copy> &copies,
              Replacements &results, Boxes &boxes, ModuleOp module) {
    auto allocation = callNamed(spread.getOperand(0).getDefiningOp(), allocateCopy, module);
    if (!allocation || allocation->getBlock() != spread->getBlock()) return false;
    Copy copy{allocation, spread, {}};
    for (auto &field : source) {
        auto value = valueBefore(field, spread);
        if (!value) return false;
        copy.fields.push_back({field.name, {spread, value}, {}});
    }
    Reads reads;
    for (auto &use : allocation.getResult(0).getUses()) {
        auto *operation = use.getOwner();
        if (operation == spread.getOperation() && use.getOperandNumber() == 0) continue;
        if (operation->getBlock() != spread->getBlock() || !spread->isBeforeInBlock(operation) ||
            !addAccess(use, copy.fields, reads, boxes, module)) return false;
    }
    if (!planReads(copy.fields, reads, results)) return false;
    copies.push_back(std::move(copy));
    return true;
}

void scalarize(func::CallOp allocation, DominanceInfo &dominance, ModuleOp module) {
    IntegerAttr count;
    if (!matchPattern(allocation.getOperand(0), m_Constant(&count)) ||
        count.getInt() < 1 || count.getInt() > 4) return;
    Fields fields;
    for (Value name : allocation.getOperands().drop_front().take_front(count.getInt())) {
        auto key = stringConstant(name);
        // ASCII field names have an exact, distinct decoding in the managed layout.
        if (!key || key.getValue() == "__proto__" ||
            !llvm::all_of(key.getValue(), [](unsigned char c) { return c != 0 && c < 128; }) ||
            fieldIndex(fields, key) >= 0) return;
        fields.push_back({key, {}, {}});
    }

    Reads reads;
    Boxes boxes;
    llvm::SmallVector<func::CallOp, 2> spreads;
    for (auto &use : allocation.getResult(0).getUses()) {
        auto *operation = use.getOwner();
        if (operation->getParentRegion() != allocation->getParentRegion()) return;
        if (auto init = callNamed(operation, initializeField, module)) {
            IntegerAttr ordinal;
            int field = fieldIndex(fields, stringConstant(init.getOperand(2)));
            if (use.getOperandNumber() != 0 || field < 0 || fields[field].initial.operation ||
                operation->getBlock() != allocation->getBlock() ||
                !matchPattern(init.getOperand(1), m_Constant(&ordinal)) || ordinal.getInt() != field) return;
            auto *definition = init.getOperand(3).getDefiningOp();
            auto box = callNamed(definition, boxNumber, module);
            if (!box) box = callNamed(definition, boxNullable, module);
            if (!box) return;
            boxes.insert(box);
            fields[field].initial = {operation, box.getOperand(0)};
        } else if (auto spread = callNamed(operation, spreadObject, module)) {
            if (use.getOperandNumber() != 1) return;
            spreads.push_back(spread);
        } else if (!addAccess(use, fields, reads, boxes, module)) return;
    }
    if (spreads.empty()) return;

    // The object has no users outside this plan. Every later operation sees
    // all its own data fields, even when the value of one is undefined.
    for (auto &field : fields) {
        if (!field.initial.operation) return;
        for (auto other : allocation.getResult(0).getUsers()) {
            if (callNamed(other, initializeField, module)) continue;
            if (!dominance.properlyDominates(field.initial.operation, other)) return;
        }
    }

    Replacements results;
    llvm::SmallVector<Copy, 2> copies;
    if (!planReads(fields, reads, results)) return;
    for (auto spread : spreads)
        if (!planCopy(spread, fields, copies, results, boxes, module)) return;

    // A field can have been assigned the result of another scalarized read.
    // Resolve those chains before erasing the original SSA definitions.
    llvm::DenseMap<Value, Value> replacements;
    for (auto [read, value] : results) replacements.try_emplace(read->getResult(0), value);
    for (auto [read, value] : results) {
        for (auto next = replacements.find(value); next != replacements.end(); next = replacements.find(value))
            value = next->second;
        if (value.getType().isF64()) {
            OpBuilder builder(read);
            Value present = builder.create<arith::ConstantIntOp>(read->getLoc(), 1, 1);
            OperationState pack(read->getLoc(), tsnet::NumberPackOp::getOperationName());
            pack.addOperands({value, present});
            pack.addTypes(read->getResult(0).getType());
            value = builder.create(pack)->getResult(0);
        }
        read->getResult(0).replaceAllUsesWith(value);
    }
    for (auto [read, value] : results) read->erase();
    for (auto &copy : copies) {
        eraseWrites(copy.fields, false);
        copy.spread.erase();
        copy.allocation.erase();
    }
    eraseWrites(fields, true);
    allocation.erase();
    for (auto *box : boxes) if (box->use_empty()) box->erase();
}

struct ScalarSpreads final : PassWrapper<ScalarSpreads, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ScalarSpreads)
    StringRef getArgument() const override { return "tsnet-scalar-spreads"; }
    StringRef getDescription() const override { return "Keep non-escaping numeric spread fields in SSA"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        Type value = tsnet::ValueType::get(context), text = tsnet::StringType::get(context);
        Type number = tsnet::NumberType::get(context), integer = IntegerType::get(context, 32);
        auto external = [&](StringRef name, TypeRange inputs, TypeRange outputs) {
            auto fn = module.lookupSymbol<func::FuncOp>(name);
            return fn && fn.isExternal() && fn.isPrivate() &&
                fn.getFunctionType() == FunctionType::get(context, inputs, outputs);
        };
        if (!external(allocateRecord, {integer, text, text, text, text}, {value}) ||
            !external(allocateCopy, {}, {value}) ||
            !external(initializeField, {value, integer, text, value}, {}) ||
            !external(spreadObject, {value, value}, {}) ||
            !external(writeField, {value, value, number}, {}) ||
            !external(boxString, {text}, {value}) ||
            !external(boxNumber, {Float64Type::get(context)}, {value}) ||
            !external(boxNullable, {number}, {value})) return;

        llvm::SmallVector<func::CallOp> allocations;
        module.walk([&](func::CallOp call) {
            if (callNamed(call, allocateRecord, module)) allocations.push_back(call);
        });
        DominanceInfo dominance(module);
        for (auto allocation : allocations) scalarize(allocation, dominance, module);
    }
};
} // namespace

void registerScalarSpreads() { mlir::PassRegistration<ScalarSpreads>(); }

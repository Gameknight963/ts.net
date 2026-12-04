#include "tsnet_dialect.h"
#include "mlir/Analysis/CFGLoopInfo.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/IRMapping.h"
#include "mlir/IR/Matchers.h"
#include "mlir/IR/SymbolTable.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallVector.h"
#include <iterator>

namespace {
using namespace mlir;

struct Slot {
    int32_t symbol, index;
    bool operator==(const Slot &other) const { return symbol == other.symbol && index == other.index; }
};

bool slotOf(func::CallOp call, Slot &slot) {
    IntegerAttr symbol, index;
    if (!matchPattern(call.getOperand(1), m_Constant(&symbol)) ||
        !matchPattern(call.getOperand(2), m_Constant(&index)) || index.getInt() < 0)
        return false;
    slot = {static_cast<int32_t>(symbol.getInt()), static_cast<int32_t>(index.getInt())};
    return true;
}

bool isTrue(Value input) {
    IntegerAttr constant;
    return matchPattern(input, m_Constant(&constant)) && constant.getValue().isOne();
}

struct Imports {
    func::FuncOp create, declare, write, read, toInt32;
    bool complete() const { return create && declare && write && read && toInt32; }
};

struct Conversion {
    func::CallOp call, read;
    Operation *payload, *defined, *select;
    Slot slot;
};

bool captureConversion(func::CallOp call, Value frame, Imports &imports, Conversion &result) {
    if (call.getCallee() != imports.toInt32.getSymName()) return false;
    Value input = call.getOperand(0);
    auto select = input.getDefiningOp<arith::SelectOp>();
    tsnet::NumberDefinedOp defined;
    if (select) {
        FloatAttr missing;
        defined = select.getCondition().getDefiningOp<tsnet::NumberDefinedOp>();
        if (!input.hasOneUse() || !defined || !defined->getResult(0).hasOneUse() ||
            !matchPattern(select.getFalseValue(), m_Constant(&missing)) || !missing.getValue().isNaN())
            return false;
        input = select.getTrueValue();
    }
    auto payload = input.getDefiningOp<tsnet::NumberPayloadOp>();
    if (!payload || !input.hasOneUse()) return false;
    Value number = payload->getOperand(0);
    auto read = number.getDefiningOp<func::CallOp>();
    Slot slot;
    if (!read || read.getCallee() != imports.read.getSymName() || read.getOperand(0) != frame ||
        !slotOf(read, slot) ||
        (defined ? defined->getOperand(0) != number || !llvm::hasNItems(number.getUses(), 2) : !number.hasOneUse()))
        return false;
    result = {call, read, payload.getOperation(), defined ? defined.getOperation() : nullptr,
        select ? select.getOperation() : nullptr, slot};
    return true;
}

struct Initializer {
    func::CallOp operation;
    Value number;
};

Initializer initializeAt(Value frame, Slot slot, func::CallOp site, DominanceInfo &dominance, Imports &imports) {
    auto create = frame.getDefiningOp<func::CallOp>();
    IntegerAttr count;
    if (!create || create.getCallee() != imports.create.getSymName() ||
        !matchPattern(create.getOperand(1), m_Constant(&count)) || slot.index >= count.getInt())
        return {};

    func::CallOp declare, write;
    for (Operation *user : frame.getUsers()) {
        auto call = dyn_cast<func::CallOp>(user);
        if (!call || (call.getCallee() != imports.declare.getSymName() && call.getCallee() != imports.write.getSymName()) ||
            call.getOperand(0) != frame) continue;
        Slot candidate;
        if (!slotOf(call, candidate) || !(candidate == slot) || !dominance.properlyDominates(call, site)) continue;
        auto &match = call.getCallee() == imports.declare.getSymName() ? declare : write;
        if (match) return {};
        match = call;
    }
    if (!declare || !isTrue(declare.getOperand(5))) return {};
    // Frame writes, including initialization, reject an initialized const.
    // Reads in the clone therefore see this same binding after a successful initialization.
    if (isTrue(declare.getOperand(4))) return {declare, declare.getOperand(3)};
    IntegerAttr unset;
    if (!matchPattern(declare.getOperand(4), m_Constant(&unset)) || !unset.getValue().isZero() ||
        !write || !isTrue(write.getOperand(4)) ||
        !dominance.properlyDominates(declare, write)) return {};
    return {write, write.getOperand(3)};
}

func::FuncOp cloneWithCaptures(func::FuncOp original, ArrayRef<Slot> slots, ArrayRef<Conversion> conversions,
                              SymbolTable &symbols) {
    IRMapping mapping;
    auto worker = cast<func::FuncOp>(original->clone(mapping));
    worker.setSymName((original.getSymName() + "_const_args").str());
    SymbolTable::setSymbolVisibility(worker, SymbolTable::Visibility::Private);
    symbols.insert(worker);
    OpBuilder builder(worker);
    auto start = worker.getNumArguments();
    for (unsigned index = 0; index < slots.size(); ++index)
        worker.insertArgument(start + index, builder.getI32Type(), builder.getDictionaryAttr({}), worker.getLoc());
    for (auto &conversion : conversions) {
        unsigned index = std::distance(slots.begin(), llvm::find(slots, conversion.slot));
        Value converted = mapping.lookup(conversion.call->getResult(0));
        converted.replaceAllUsesWith(worker.getArgument(start + index));
        converted.getDefiningOp()->erase();
        for (Operation *part : {conversion.select, conversion.defined, conversion.payload, conversion.read.operator->()})
            if (part) mapping.lookup(part->getResult(0)).getDefiningOp()->erase();
    }
    return worker;
}

struct ConstantCaptureArguments final : PassWrapper<ConstantCaptureArguments, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ConstantCaptureArguments)
    StringRef getArgument() const override { return "tsnet-const-capture-arguments"; }
    StringRef getDescription() const override { return "Pass immutable captured integers into direct loop calls"; }

    void runOnOperation() override {
        auto module = getOperation();
        SymbolTable symbols(module);
        OpBuilder builder(module);
        auto value = tsnet::ValueType::get(&getContext());
        auto number = tsnet::NumberType::get(&getContext());
        auto i32 = builder.getI32Type(), i1 = builder.getI1Type();
        auto external = [&](StringRef name, TypeRange args, TypeRange results) -> func::FuncOp {
            auto fn = symbols.lookup<func::FuncOp>(name);
            return fn && fn.isExternal() && fn.isPrivate() && llvm::equal(fn.getArgumentTypes(), args) &&
                llvm::equal(fn.getResultTypes(), results) ? fn : func::FuncOp{};
        };
        Imports imports{
            external("__tsnet_frame_create_slots", {value, i32}, {value}),
            external("__tsnet_frame_declare_number_slot", {value, i32, i32, number, i1, i1}, {}),
            external("__tsnet_frame_write_number_slot", {value, i32, i32, number, i1}, {}),
            external("__tsnet_frame_read_number_slot", {value, i32, i32}, {number}),
            external("__tsnet_int32", {builder.getF64Type()}, {i32}),
        };
        if (!imports.complete()) return;

        llvm::SmallVector<func::FuncOp> functions;
        for (auto fn : module.getOps<func::FuncOp>())
            if (!fn.isExternal()) functions.push_back(fn);
        DenseMap<Operation *, func::FuncOp> workers;
        DenseMap<Operation *, Value> converted;
        for (auto caller : functions) {
            if (caller.getBody().hasOneBlock()) continue;
            llvm::SmallVector<func::CallOp> sites;
            for (auto &block : caller.getBody())
                for (auto call : block.getOps<func::CallOp>()) {
                    if (call->getNumOperands() == 0) continue;
                    auto frame = call.getOperand(0).getDefiningOp<func::CallOp>();
                    if (frame && frame.getCallee() == imports.create.getSymName()) sites.push_back(call);
                }
            if (sites.empty()) continue;
            DominanceInfo dominance(caller);
            CFGLoopInfo loops(dominance.getDomTree(&caller.getBody()));
            if (loops.empty()) continue;
            for (auto site : sites) {
                auto *loop = loops.getLoopFor(site->getBlock());
                if (!loop) continue;
                auto target = symbols.lookup<func::FuncOp>(site.getCallee());
                if (!target || target == caller || !target.isPrivate() || target.isExternal() ||
                    target.getArgumentTypes().front() != value) continue;
                llvm::SmallVector<Conversion> conversions;
                llvm::SmallVector<Slot> slots;
                unsigned size = 0;
                bool createsFrame = false;
                for (auto &block : target.getBody()) {
                    size += block.getOperations().size();
                    for (auto call : block.getOps<func::CallOp>()) {
                        createsFrame |= call.getCallee() == imports.create.getSymName();
                        Conversion conversion{};
                        if (!captureConversion(call, target.getArgument(0), imports, conversion)) continue;
                        conversions.push_back(conversion);
                        if (!llvm::is_contained(slots, conversion.slot)) slots.push_back(conversion.slot);
                    }
                }
                // Avoid duplicating large workers or making an extra calling
                // convention for a single cheap capture.
                if (createsFrame || size > 128 || slots.size() < 2 || slots.size() > 4) continue;
                llvm::SmallVector<Initializer> initializers;
                for (Slot slot : slots) {
                    auto initializer = initializeAt(site.getOperand(0), slot, site, dominance, imports);
                    if (!initializer.operation || loop->contains(initializer.operation->getBlock())) break;
                    initializers.push_back(initializer);
                }
                if (initializers.size() != slots.size()) continue;
                auto &worker = workers[target.getOperation()];
                if (!worker) worker = cloneWithCaptures(target, slots, conversions, symbols);
                llvm::SmallVector<Value> arguments(site.getOperands());
                for (auto initializer : initializers) {
                    auto &integer = converted[initializer.operation.getOperation()];
                    if (!integer) {
                        builder.setInsertionPointAfter(initializer.operation);
                        Location loc = initializer.operation.getLoc();
                        OperationState payload(loc, tsnet::NumberPayloadOp::getOperationName());
                        payload.addTypes(builder.getF64Type());
                        payload.addOperands(initializer.number);
                        integer = builder.create<func::CallOp>(loc, imports.toInt32,
                            builder.create(payload)->getResults()).getResult(0);
                    }
                    arguments.push_back(integer);
                }
                builder.setInsertionPoint(site);
                auto call = builder.create<func::CallOp>(site.getLoc(), worker, arguments);
                site->replaceAllUsesWith(call.getResults());
                site.erase();
            }
        }
    }
};
} // namespace

void registerConstantCaptureArguments() { mlir::PassRegistration<ConstantCaptureArguments>(); }

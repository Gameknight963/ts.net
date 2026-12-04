#include "tsnet_dialect.h"
#include "mlir/Analysis/CFGLoopInfo.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/IRMapping.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/SetVector.h"
#include "llvm/ADT/SmallVector.h"

namespace {
using namespace mlir;

struct LoopRead {
    func::FuncOp frameRead, probe;
    Operation *compoundRead = nullptr;
    llvm::SmallVector<Value, 2> probeInputs;
    llvm::SmallVector<Operation *, 4> omitted;

    bool matches(Operation &op) const {
        if (compoundRead) return &op == compoundRead;
        if (!frameRead) return isa<tsnet::RecordNumberReadOp>(op);
        auto call = dyn_cast<func::CallOp>(op);
        return call && call.getCallee() == "__tsnet_frame_read_number_slot" &&
            call.getOperand(1).getDefiningOp<arith::ConstantIntOp>() &&
            call.getOperand(2).getDefiningOp<arith::ConstantIntOp>();
    }

    ValueRange operands(Operation &op) const {
        return compoundRead ? ValueRange(probeInputs) : ValueRange(op.getOperands());
    }
    bool omits(Operation &op) const { return llvm::is_contained(omitted, &op); }
};

struct KeyCountCalls {
    func::FuncOp length, keys, index, box, builtin, probe;

    explicit operator bool() const { return length && keys && index && box && builtin && probe; }

    LoopRead match(Operation &operation) {
        auto read = dyn_cast<func::CallOp>(operation);
        if (!read || read.getCallee() != length.getSymName() || !isText(read.getOperand(1), "length"))
            return {};
        auto invoke = producedBy(read.getOperand(0), keys, operation.getBlock());
        if (!invoke || !invoke.getResult(0).hasOneUse()) return {};
        auto lookup = producedBy(invoke.getOperand(0), index, operation.getBlock());
        if (!lookup || !lookup.getResult(0).hasOneUse() || lookup.getOperand(0) != invoke.getOperand(1))
            return {};
        auto key = producedBy(lookup.getOperand(1), box, operation.getBlock());
        if (!key || !key.getResult(0).hasOneUse() || !isText(key.getOperand(0), "keys")) return {};
        auto receiver = producedBy(invoke.getOperand(1), builtin, operation.getBlock());
        if (!receiver || !llvm::all_of(receiver.getResult(0).getUses(), [&](OpOperand &use) {
                return (use.getOwner() == lookup.getOperation() && use.getOperandNumber() == 0) ||
                    (use.getOwner() == invoke.getOperation() && use.getOperandNumber() == 1);
            })) return {};
        return {{}, probe, &operation, {receiver.getOperand(0), invoke.getOperand(2)},
            {receiver, key, lookup, invoke}};
    }

private:
    static bool isText(Value value, StringRef text) {
        auto constant = value.getDefiningOp<tsnet::StringConstantOp>();
        return constant && constant->getAttrOfType<StringAttr>("value").getValue() == text;
    }
    static func::CallOp producedBy(Value value, func::FuncOp function, Block *block) {
        auto call = value.getDefiningOp<func::CallOp>();
        return call && call->getBlock() == block && call.getCallee() == function.getSymName()
            ? call : func::CallOp{};
    }
};

struct LoopPaths {
    llvm::SetVector<Block *> blocks;
    Operation *read = nullptr;
    cf::CondBranchOp gate;
    bool takeTrue = false;
};

bool canMoveCondition(Value condition, Operation *entry, DominanceInfo &dominance, unsigned depth = 0) {
    if (dominance.dominates(condition, entry)) return true;
    auto *definition = condition.getDefiningOp();
    return depth < 4 && definition && isa<arith::AndIOp, arith::OrIOp, arith::XOrIOp>(definition) &&
        llvm::all_of(definition->getOperands(), [&](Value operand) {
            return canMoveCondition(operand, entry, dominance, depth + 1);
        });
}

Value moveCondition(Value condition, Operation *entry, DominanceInfo &dominance, OpBuilder &builder) {
    if (dominance.dominates(condition, entry)) return condition;
    auto *definition = condition.getDefiningOp();
    IRMapping inputs;
    for (Value operand : definition->getOperands())
        inputs.map(operand, moveCondition(operand, entry, dominance, builder));
    return builder.clone(*definition, inputs)->getResult(0);
}

bool findPurePath(CFGLoop &loop, Block *exit, Operation *entry, DominanceInfo &dominance,
                  const LoopRead &kind, LoopPaths &path) {
    path.blocks.insert(loop.getHeader());
    bool reachesExit = false;
    unsigned operations = 0;
    for (unsigned i = 0; i < path.blocks.size(); i++) {
        Block *block = path.blocks[i];
        for (Operation &op : *block) {
            if (++operations > 64) return false;
            if (kind.matches(op)) {
                if (path.read ||
                    !llvm::all_of(kind.operands(op), [&](Value operand) { return dominance.dominates(operand, entry); }))
                    return false;
                path.read = &op;
            } else if (!kind.omits(op) && !isa<cf::BranchOp, cf::CondBranchOp, tsnet::NumberPackOp, tsnet::NumberPayloadOp,
                            tsnet::NumberDefinedOp, arith::ConstantOp, arith::AddIOp, arith::SubIOp,
                            arith::MulIOp, arith::AddFOp, arith::SubFOp, arith::MulFOp, arith::DivFOp,
                            arith::NegFOp, arith::CmpIOp, arith::CmpFOp, arith::SelectOp, arith::SIToFPOp,
                            arith::AndIOp, arith::OrIOp, arith::XOrIOp>(op)) {
                return false;
            }
        }
        auto *end = block->getTerminator();
        for (unsigned successorIndex = 0; successorIndex < end->getNumSuccessors(); successorIndex++) {
            if (path.gate && end == path.gate.getOperation() && successorIndex != (path.takeTrue ? 0u : 1u)) continue;
            Block *successor = end->getSuccessor(successorIndex);
            if (successor == exit) reachesExit = true;
            else if (loop.contains(successor)) path.blocks.insert(successor);
            else return false;
        }
    }
    return reachesExit && path.read && (!path.gate || path.blocks.contains(path.gate->getBlock()));
}

bool tryVersionLoop(CFGLoop &loop, DominanceInfo &dominance, const LoopRead &kind) {
    if (!loop.isInnermost() || loop.getNumBlocks() > 12) return false;
    auto *preheader = loop.getLoopPredecessor();
    auto *exit = loop.getExitBlock();
    auto *from = exit ? exit->getSinglePredecessor() : nullptr;
    if (!preheader || !from || !loop.contains(from)) return false;
    auto entry = dyn_cast<cf::BranchOp>(preheader->getTerminator());
    auto outgoing = dyn_cast<BranchOpInterface>(from->getTerminator());
    if (!entry || !outgoing || entry.getDest() != loop.getHeader()) return false;
    unsigned exitEdge = 0;
    while (outgoing->getSuccessor(exitEdge) != exit) ++exitEdge;

    LoopPaths path;
    if (!findPurePath(loop, exit, entry, dominance, kind, path)) {
        bool found = false;
        for (Block *block : loop.getBlocks()) {
            auto gate = dyn_cast<cf::CondBranchOp>(block->getTerminator());
            if (!gate || !loop.contains(gate.getTrueDest()) || !loop.contains(gate.getFalseDest()) ||
                !canMoveCondition(gate.getCondition(), entry, dominance)) continue;
            for (bool takeTrue : {true, false}) {
                LoopPaths candidate;
                candidate.gate = gate;
                candidate.takeTrue = takeTrue;
                if (findPurePath(loop, exit, entry, dominance, kind, candidate)) {
                    path = std::move(candidate);
                    found = true;
                    break;
                }
            }
            if (found) break;
        }
        if (!found) return false;
    }

    // A shared exit needs explicit arguments for values that previously
    // dominated it through the only incoming edge.
    llvm::SmallVector<Value> liveOut;
    auto addLiveOut = [&](Value value) {
        bool escapes = false;
        for (auto &use : value.getUses()) {
            Block *user = use.getOwner()->getBlock();
            if (loop.contains(user)) continue;
            if (user != exit || !path.blocks.contains(value.getParentBlock())) return false;
            escapes = true;
        }
        if (escapes) liveOut.push_back(value);
        return liveOut.size() <= 8;
    };
    for (Block *block : loop.getBlocks()) {
        for (Value arg : block->getArguments())
            if (!addLiveOut(arg)) return false;
        for (Operation &op : *block)
            for (Value result : op.getResults())
                if (!addLiveOut(result)) return false;
    }

    OpBuilder builder(entry);
    Location loc = path.read->getLoc();
    auto makeScalar = [&](StringRef name, Type type, ValueRange operands) {
        OperationState state(loc, name);
        state.addTypes(type);
        state.addOperands(operands);
        return builder.create(state)->getResult(0);
    };
    Value checked = kind.probe
        ? builder.create<func::CallOp>(loc, kind.probe, kind.operands(*path.read)).getResult(0)
        : makeScalar(tsnet::RecordNumberProbeOp::getOperationName(), path.read->getResult(0).getType(),
                     path.read->getOperands());
    Value useFast = makeScalar(tsnet::NumberDefinedOp::getOperationName(), builder.getI1Type(), checked);
    if (path.gate) {
        Value condition = moveCondition(path.gate.getCondition(), entry, dominance, builder);
        if (!path.takeTrue)
            condition = builder.create<arith::XOrIOp>(loc, condition, builder.create<arith::ConstantIntOp>(loc, 1, 1));
        useFast = builder.create<arith::AndIOp>(loc, useFast, condition);
    }
    Value payload = makeScalar(tsnet::NumberPayloadOp::getOperationName(), builder.getF64Type(), checked);
    Value present = builder.create<arith::ConstantIntOp>(loc, 1, 1);
    IRMapping mapping;
    mapping.map(path.read->getResult(0), makeScalar(tsnet::NumberPackOp::getOperationName(), checked.getType(), {payload, present}));
    for (Block *block : path.blocks) {
        auto *copy = new Block;
        exit->getParent()->getBlocks().insert(exit->getIterator(), copy);
        mapping.map(block, copy);
        for (auto arg : block->getArguments())
            mapping.map(arg, copy->addArgument(arg.getType(), arg.getLoc()));
    }
    for (Block *block : path.blocks) {
        builder.setInsertionPointToEnd(mapping.lookup(block));
        for (Operation &op : *block) {
            if (&op == path.read || kind.omits(op)) continue;
            if (path.gate && &op == path.gate.getOperation()) {
                auto operands = path.takeTrue ? path.gate.getTrueDestOperands() : path.gate.getFalseDestOperands();
                builder.create<cf::BranchOp>(op.getLoc(), mapping.lookup(op.getSuccessor(path.takeTrue ? 0 : 1)), operands);
            } else builder.clone(op, mapping);
        }
    }
    for (Block *block : path.blocks)
        for (Operation &op : *mapping.lookup(block))
            for (OpOperand &operand : op.getOpOperands())
                operand.set(mapping.lookupOrDefault(operand.get()));

    auto copiedExit = cast<BranchOpInterface>(mapping.lookup(from)->getTerminator());
    for (Value value : liveOut) {
        Value merged = exit->addArgument(value.getType(), value.getLoc());
        value.replaceUsesWithIf(merged, [&](OpOperand &use) { return use.getOwner()->getBlock() == exit; });
        outgoing.getSuccessorOperands(exitEdge).append(value);
        copiedExit.getSuccessorOperands(exitEdge).append(mapping.lookup(value));
    }
    builder.setInsertionPoint(entry);
    builder.create<cf::CondBranchOp>(entry.getLoc(), useFast, mapping.lookup(loop.getHeader()), entry.getDestOperands(),
                                   loop.getHeader(), entry.getDestOperands());
    entry.erase();
    return true;
}

struct GuardedLoopReads final : PassWrapper<GuardedLoopReads, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(GuardedLoopReads)
    StringRef getArgument() const override { return "tsnet-guard-loop-reads"; }
    StringRef getDescription() const override { return "Reuse proven own data reads on pure loop paths"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto i32 = IntegerType::get(&getContext(), 32);
        auto frameType = FunctionType::get(&getContext(), {tsnet::ValueType::get(&getContext()), i32, i32},
                                          {tsnet::NumberType::get(&getContext())});
        auto frameHelper = [&](StringRef name) -> func::FuncOp {
            auto function = module.lookupSymbol<func::FuncOp>(name);
            if (!function || !function.isExternal() || function.getFunctionType() != frameType) return {};
            return function;
        };
        LoopRead frame{frameHelper("__tsnet_frame_read_number_slot"), frameHelper("__tsnet_frame_probe_read_number")};
        Type value = tsnet::ValueType::get(&getContext()), text = tsnet::StringType::get(&getContext());
        Type number = tsnet::NumberType::get(&getContext());
        auto external = [&](StringRef name, TypeRange arguments, Type result) {
            auto function = module.lookupSymbol<func::FuncOp>(name);
            return function && function.isExternal() && function.isPrivate() &&
                function.getFunctionType() == FunctionType::get(&getContext(), arguments, {result})
                ? function : func::FuncOp{};
        };
        KeyCountCalls keyCounts{
            external("__tsnet_property_get_number", {value, text}, number),
            external("__tsnet_call_argument", {value, value, value}, value),
            external("__tsnet_index_get", {value, value}, value),
            external("__tsnet_box_string", {text}, value),
            external("__tsnet_builtin_by_id", {i32}, value),
            external("__tsnet_probe_object_keys_length", {i32, value}, number),
        };
        for (func::FuncOp function : module.getOps<func::FuncOp>()) {
            if (function.isExternal() || function.getBody().hasOneBlock()) continue;
            auto versionRead = [&](const LoopRead &kind) {
                if (!llvm::any_of(function.getBody(), [&](Block &block) {
                    return llvm::any_of(block, [&](Operation &op) { return kind.matches(op); });
                })) return false;
                DominanceInfo dominance(function);
                CFGLoopInfo loops(dominance.getDomTree(&function.getBody()));
                // Do not use the old dominator tree after rewriting a function.
                for (CFGLoop *loop : loops)
                    if (tryVersionLoop(*loop, dominance, kind)) return true;
                return false;
            };
            if (versionRead({}) || (frame.frameRead && frame.probe && versionRead(frame)) || !keyCounts) continue;
            for (Block &block : function.getBody()) {
                bool rewritten = false;
                for (Operation &op : block) {
                    auto candidate = keyCounts.match(op);
                    if (!candidate.compoundRead || !versionRead(candidate)) continue;
                    rewritten = true;
                    break;
                }
                if (rewritten) break;
            }
        }
    }
};
}

void registerGuardedLoopReads() { mlir::PassRegistration<GuardedLoopReads>(); }

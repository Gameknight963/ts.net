#include "tsnet_dialect.h"
#include "mlir/Analysis/CFGLoopInfo.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Pass/Pass.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallVector.h"

namespace {
using namespace mlir;

struct CopyImports {
    func::FuncOp read, write, frameRead, copy, frameCopy, typedRead, typedWrite, typedCopy;
};

func::FuncOp external(ModuleOp module, StringRef name, TypeRange inputs, TypeRange results) {
    auto function = module.lookupSymbol<func::FuncOp>(name);
    return function && function.isExternal() && function.isPrivate() &&
        llvm::equal(function.getArgumentTypes(), inputs) && llvm::equal(function.getResultTypes(), results)
        ? function : func::FuncOp{};
}

bool calls(func::CallOp call, func::FuncOp function) {
    return call && function && call.getCallee() == function.getSymName();
}

template <typename Rewrite>
void versionByteLoops(ModuleOp module, func::FuncOp indexed, Rewrite rewrite) {
    for (func::FuncOp function : module.getOps<func::FuncOp>()) {
        if (function.isExternal() || function.getBody().hasOneBlock()) continue;
        auto found = function.walk([&](func::CallOp call) {
            return calls(call, indexed) ? WalkResult::interrupt() : WalkResult::advance();
        });
        if (!found.wasInterrupted()) continue;
        DominanceInfo dominance(function);
        CFGLoopInfo loops(dominance.getDomTree(&function.getBody()));
        llvm::SmallVector<CFGLoop *> work(loops.begin(), loops.end());
        while (!work.empty()) {
            auto *loop = work.pop_back_val();
            // The analysis only describes the original CFG.
            if (loop->isInnermost()) {
                if (rewrite(*loop, dominance)) break;
            } else work.append(loop->begin(), loop->end());
        }
    }
}

bool trueValue(Value value) {
    IntegerAttr number;
    return matchPattern(value, m_Constant(&number)) && number.getValue().isOne();
}

bool nanValue(Value value) {
    FloatAttr number;
    return matchPattern(value, m_Constant(&number)) && number.getValue().isNaN();
}

bool oneValue(Value value) {
    FloatAttr number;
    return matchPattern(value, m_Constant(&number)) && number.getValueAsDouble() == 1.0;
}

bool copiesReadResult(Value stored, Value loaded, bool typed) {
    if (stored == loaded) return true;
    if (typed) {
        auto select = stored.getDefiningOp<arith::SelectOp>();
        if (!select) return false;
        auto payload = select.getTrueValue().getDefiningOp<tsnet::NumberPayloadOp>();
        auto presence = select.getCondition().getDefiningOp<tsnet::NumberDefinedOp>();
        FloatAttr zero;
        return payload && presence && payload->getOperand(0) == loaded && presence->getOperand(0) == loaded &&
            (nanValue(select.getFalseValue()) ||
                (matchPattern(select.getFalseValue(), m_Constant(&zero)) && zero.getValueAsDouble() == 0.0));
    }
    auto pack = stored.getDefiningOp<tsnet::NumberPackOp>();
    if (!pack) return false;
    auto payload = pack->getOperand(0).getDefiningOp<tsnet::NumberPayloadOp>();
    auto presence = pack->getOperand(1).getDefiningOp<tsnet::NumberDefinedOp>();
    return payload && presence && payload->getOperand(0) == loaded && presence->getOperand(0) == loaded;
}

template <typename Invariant>
bool receiverOperands(Value first, Value second, ArrayRef<func::CallOp> frameReads,
                      Invariant invariant, llvm::SmallVectorImpl<Value> &inputs) {
    if (frameReads.empty()) {
        if (first != second || !invariant(first)) return false;
        inputs.push_back(first);
        return true;
    }
    auto from = first.getDefiningOp<func::CallOp>(), to = second.getDefiningOp<func::CallOp>();
    if (!llvm::is_contained(frameReads, from) || !llvm::is_contained(frameReads, to) ||
        (from == to && frameReads.size() != 1) || !llvm::equal(from.getOperands(), to.getOperands()) ||
        !llvm::all_of(to.getOperands(), invariant)) return false;
    inputs.append(to.operand_begin(), to.operand_end());
    return true;
}

bool tryCopyLoop(CFGLoop &loop, DominanceInfo &dominance, const CopyImports &imports, bool typed) {
    Block *header = loop.getHeader();
    if (loop.getNumBlocks() != 2 || header->getNumArguments() != 2) return false;
    Value index = header->getArgument(0), present = header->getArgument(1);
    if (!index.getType().isF64() || !present.getType().isInteger(1)) return false;
    auto condition = dyn_cast<cf::CondBranchOp>(header->getTerminator());
    if (!condition || !condition.getTrueDestOperands().empty()) return false;
    Block *body = condition.getTrueDest(), *exit = condition.getFalseDest();
    if (!loop.contains(body) || body == header || loop.contains(exit) || body->getNumArguments() != 0) return false;
    auto compare = condition.getCondition().getDefiningOp<arith::CmpFOp>();
    if (!compare || compare->getBlock() != header || compare.getPredicate() != arith::CmpFPredicate::OLT ||
        compare.getFastmath() != arith::FastMathFlags::none) return false;
    auto selected = compare.getLhs().getDefiningOp<arith::SelectOp>();
    if (!selected || selected->getBlock() != header || selected.getCondition() != present ||
        selected.getTrueValue() != index || !nanValue(selected.getFalseValue())) return false;

    auto back = dyn_cast<cf::BranchOp>(body->getTerminator());
    if (!back || back.getDest() != header || back.getDestOperands().size() != 2 ||
        !trueValue(back.getDestOperands()[1])) return false;
    auto next = back.getDestOperands()[0].getDefiningOp<arith::AddFOp>();
    if (!next || next->getBlock() != body || next.getFastmath() != arith::FastMathFlags::none ||
        next.getLhs() != selected.getResult() || !oneValue(next.getRhs())) return false;

    llvm::SmallVector<std::pair<Operation *, unsigned>> incoming;
    for (Block *predecessor : header->getPredecessors()) {
        if (loop.contains(predecessor)) continue;
        Operation *end = predecessor->getTerminator();
        if (!isa<cf::BranchOp, cf::CondBranchOp>(end)) return false;
        if (auto branch = dyn_cast<cf::CondBranchOp>(end)) {
            auto priorProbe = branch.getCondition().getDefiningOp<func::CallOp>();
            if (calls(priorProbe, imports.copy) || calls(priorProbe, imports.frameCopy) ||
                calls(priorProbe, imports.typedCopy)) return false;
        }
        for (unsigned i = 0; i < end->getNumSuccessors(); i++)
            if (end->getSuccessor(i) == header && !llvm::is_contained(incoming, std::make_pair(end, i)))
                incoming.emplace_back(end, i);
    }
    if (incoming.empty()) return false;

    auto invariant = [&](Value value) {
        return !loop.contains(value.getParentBlock()) && llvm::all_of(incoming, [&](auto edge) {
            return dominance.dominates(value, edge.first);
        });
    };
    auto canMove = [&](Value value) {
        if (invariant(value)) return true;
        auto select = value.getDefiningOp<arith::SelectOp>();
        return select && llvm::all_of(select->getOperands(), invariant);
    };
    Value limit = compare.getRhs();
    if (!canMove(limit)) return false;

    func::CallOp read, write;
    llvm::SmallVector<func::CallOp, 2> frameReads;
    for (Operation &op : *body) {
        if (auto call = dyn_cast<func::CallOp>(op)) {
            if (calls(call, typed ? imports.typedRead : imports.read) && !read) read = call;
            else if (calls(call, typed ? imports.typedWrite : imports.write) && !write) write = call;
            else if (!typed && calls(call, imports.frameRead) && frameReads.size() < 2) frameReads.push_back(call);
            else return false;
        } else if (!isa<cf::BranchOp, arith::ConstantOp, arith::SelectOp, arith::AddFOp, arith::SubFOp,
                        tsnet::NumberPackOp, tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op)) return false;
    }
    if (!read || !write || !read->isBeforeInBlock(write) ||
        !copiesReadResult(write.getOperand(2), read.getResult(0), typed)) return false;
    auto currentIndex = [&](Value candidate) {
        return candidate == selected.getResult() || (typed && candidate == index);
    };
    Value sourceKey = read.getOperand(1);
    if (typed) {
        if (!currentIndex(write.getOperand(1))) return false;
    } else {
        auto destinationIndex = write.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
        auto sourceIndex = sourceKey.getDefiningOp<tsnet::NumberPackOp>();
        if (!destinationIndex || destinationIndex->getOperand(0) != index ||
            destinationIndex->getOperand(1) != present || !sourceIndex ||
            !trueValue(sourceIndex->getOperand(1))) return false;
        sourceKey = sourceIndex->getOperand(0);
    }
    auto previous = sourceKey.getDefiningOp<arith::SubFOp>();
    if (!previous || previous.getFastmath() != arith::FastMathFlags::none ||
        !currentIndex(previous.getLhs()) || !canMove(previous.getRhs())) return false;

    llvm::SmallVector<Value> inputs;
    if (!receiverOperands(read.getOperand(0), write.getOperand(0), frameReads, invariant, inputs)) return false;
    auto probe = typed ? imports.typedCopy : frameReads.empty() ? imports.copy : imports.frameCopy;
    if (!probe) return false;

    auto carried = [&](Value value) { return value == index || value == present || value == selected.getResult(); };
    if (!llvm::all_of(condition.getFalseDestOperands(), [&](Value value) { return carried(value) || invariant(value); }))
        return false;
    llvm::SmallVector<Value, 3> liveOut;
    auto checkUses = [&](Value value) {
        bool escapes = false;
        for (auto &use : value.getUses()) {
            Block *user = use.getOwner()->getBlock();
            if (loop.contains(user)) continue;
            if (!carried(value) || user != exit || exit->getSinglePredecessor() != header) return false;
            escapes = true;
        }
        if (escapes) liveOut.push_back(value);
        return true;
    };
    if (!checkUses(index) || !checkUses(present)) return false;
    for (Operation &op : *header) {
        if (&op != selected.getOperation() && &op != compare.getOperation() && &op != condition.getOperation() &&
            !isa<arith::SelectOp, arith::ConstantOp>(op)) return false;
        if (!llvm::all_of(op.getResults(), checkUses)) return false;
    }
    for (Operation &op : *body)
        if (!llvm::all_of(op.getResults(), checkUses)) return false;

    Location loc = write.getLoc();
    OpBuilder builder(condition);
    Block *guard = builder.createBlock(header, {index.getType(), present.getType()}, {index.getLoc(), present.getLoc()});
    auto move = [&](Value value) {
        return invariant(value) ? value : builder.clone(*value.getDefiningOp())->getResult(0);
    };
    Value end = move(limit);
    inputs.append(guard->args_begin(), guard->args_end());
    inputs.push_back(end);
    inputs.push_back(move(previous.getRhs()));
    Value copied = builder.create<func::CallOp>(loc, probe, inputs).getResult(0);
    Value yes = builder.create<arith::ConstantIntOp>(loc, 1, 1);
    auto updated = [&](Value value) -> Value { return value == present ? yes : carried(value) ? end : value; };
    llvm::SmallVector<Value> exitValues;
    for (Value value : condition.getFalseDestOperands()) exitValues.push_back(updated(value));
    for (Value value : liveOut) {
        Value merged = exit->addArgument(value.getType(), value.getLoc());
        value.replaceUsesWithIf(merged, [&](OpOperand &use) { return use.getOwner()->getBlock() == exit; });
        condition.getFalseDestOperandsMutable().append(value);
        exitValues.push_back(updated(value));
    }
    builder.create<cf::CondBranchOp>(loc, copied, exit, exitValues, header, guard->getArguments());
    for (auto [terminator, edge] : incoming) terminator->setSuccessor(guard, edge);
    return true;
}

struct ForwardByteCopies final : PassWrapper<ForwardByteCopies, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ForwardByteCopies)
    StringRef getArgument() const override { return "tsnet-forward-byte-copies"; }
    StringRef getDescription() const override { return "Copy initialized byte ranges instead of forward index loops"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        auto value = tsnet::ValueType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto i1 = IntegerType::get(context, 1);
        auto f64 = Float64Type::get(context);
        auto bytes = tsnet::Uint8ArrayType::get(context);
        CopyImports imports{
            external(module, "__tsnet_index_get_number", {value, number}, {number}),
            external(module, "__tsnet_index_set_number_key", {value, number, number}, {}),
            external(module, "__tsnet_frame_read_slot", {value, i32, i32}, {value}),
            external(module, "__tsnet_try_forward_byte_copy", {value, f64, i1, f64, f64}, {i1}),
            external(module, "__tsnet_try_frame_forward_byte_copy", {value, i32, i32, f64, i1, f64, f64}, {i1}),
            external(module, "__tsnet_uint8_read", {bytes, f64}, {number}),
            external(module, "__tsnet_write_uint8_array", {bytes, f64, f64}, {}),
            external(module, "__tsnet_try_typed_forward_byte_copy", {bytes, f64, i1, f64, f64}, {i1})
        };
        if (imports.read && imports.write && imports.copy)
            versionByteLoops(module, imports.write, [&](CFGLoop &loop, DominanceInfo &dominance) {
                return tryCopyLoop(loop, dominance, imports, false);
            });
        if (imports.typedRead && imports.typedWrite && imports.typedCopy)
            versionByteLoops(module, imports.typedWrite, [&](CFGLoop &loop, DominanceInfo &dominance) {
                return tryCopyLoop(loop, dominance, imports, true);
            });
    }
};

struct PrefixImports {
    func::FuncOp read, frameRead, prefix, framePrefix, typedRead, typedPrefix, viewRead, viewPrefix;
};

bool readEquality(Value condition, Value first, Value second) {
    // With both indices in range, the reads are present numbers. Match the
    // equality and the possible Undefined branches without executing them.
    Value equal = condition;
    if (auto select = condition.getDefiningOp<arith::SelectOp>()) {
        auto both = select.getCondition().getDefiningOp<arith::AndIOp>();
        auto neither = select.getFalseValue().getDefiningOp<arith::XOrIOp>();
        auto any = neither ? neither.getLhs().getDefiningOp<arith::OrIOp>() : arith::OrIOp{};
        if (!both || !neither || !trueValue(neither.getRhs()) || !any ||
            any.getLhs() != both.getLhs() || any.getRhs() != both.getRhs()) return false;
        auto firstPresent = both.getLhs().getDefiningOp<tsnet::NumberDefinedOp>();
        auto secondPresent = both.getRhs().getDefiningOp<tsnet::NumberDefinedOp>();
        if (!firstPresent || !secondPresent ||
            firstPresent->getOperand(0) != first || secondPresent->getOperand(0) != second) return false;
        equal = select.getTrueValue();
    }
    auto compare = equal.getDefiningOp<arith::CmpFOp>();
    if (!compare || compare.getPredicate() != arith::CmpFPredicate::OEQ ||
        compare.getFastmath() != arith::FastMathFlags::none) return false;
    auto left = compare.getLhs().getDefiningOp<tsnet::NumberPayloadOp>();
    auto right = compare.getRhs().getDefiningOp<tsnet::NumberPayloadOp>();
    return left && right && left->getOperand(0) == first && right->getOperand(0) == second;
}

bool tryPrefixLoop(CFGLoop &loop, DominanceInfo &dominance, const PrefixImports &imports, func::FuncOp read) {
    bool view = read == imports.viewRead;
    bool typed = view || read == imports.typedRead;
    Block *header = loop.getHeader();
    if (loop.getNumBlocks() != 4 || header->getNumArguments() != 1) return false;
    Value count = header->getArgument(0);
    if (!count.getType().isF64()) return false;
    auto bound = dyn_cast<cf::CondBranchOp>(header->getTerminator());
    if (!bound || !bound.getTrueDestOperands().empty() || bound.getFalseDestOperands().size() != 1) return false;
    Block *reads = bound.getTrueDest(), *join = bound.getFalseDest();
    if (!loop.contains(reads) || !loop.contains(join) || reads == join || reads == header || join == header ||
        reads->getNumArguments() != 0 || join->getNumArguments() != 1 ||
        reads->getSinglePredecessor() != header) return false;
    auto compare = bound.getCondition().getDefiningOp<arith::CmpFOp>();
    if (!compare || compare->getBlock() != header || compare.getPredicate() != arith::CmpFPredicate::OLT ||
        compare.getFastmath() != arith::FastMathFlags::none || compare.getLhs() != count) return false;
    Value whenOutOfRange = bound.getFalseDestOperands().front();
    IntegerAttr flag;
    if (whenOutOfRange != compare.getResult() &&
        !(matchPattern(whenOutOfRange, m_Constant(&flag)) && flag.getValue().isZero())) return false;
    auto match = dyn_cast<cf::CondBranchOp>(join->getTerminator());
    if (!match || &join->front() != match.getOperation() || match.getCondition() != join->getArgument(0) ||
        !match.getTrueDestOperands().empty() || !match.getFalseDestOperands().empty()) return false;
    Block *step = match.getTrueDest(), *exit = match.getFalseDest();
    if (!loop.contains(step) || step == header || step == reads || step == join || loop.contains(exit) ||
        step->getNumArguments() != 0 || step->getSinglePredecessor() != join || exit->getSinglePredecessor() != join)
        return false;
    auto repeat = dyn_cast<cf::BranchOp>(step->getTerminator());
    if (!repeat || repeat.getDest() != header || repeat.getDestOperands().size() != 1) return false;
    auto next = repeat.getDestOperands().front().getDefiningOp<arith::AddFOp>();
    if (!next || &step->front() != next.getOperation() || next->getNextNode() != repeat.getOperation() ||
        next.getFastmath() != arith::FastMathFlags::none || next.getLhs() != count || !oneValue(next.getRhs())) return false;
    auto test = dyn_cast<cf::BranchOp>(reads->getTerminator());
    if (!test || test.getDest() != join || test.getDestOperands().size() != 1 ||
        std::distance(join->pred_begin(), join->pred_end()) != 2) return false;

    auto *entryBlock = loop.getLoopPredecessor();
    if (!entryBlock) return false;
    if (llvm::any_of(*entryBlock, [&](Operation &op) {
        auto call = dyn_cast<func::CallOp>(op);
        return calls(call, imports.prefix) || calls(call, imports.framePrefix) ||
            calls(call, imports.typedPrefix) || calls(call, imports.viewPrefix);
    })) return false;
    auto entry = dyn_cast<BranchOpInterface>(entryBlock->getTerminator());
    if (!entry) return false;
    unsigned edge = 0;
    while (edge < entry->getNumSuccessors() && entry->getSuccessor(edge) != header) ++edge;
    if (edge == entry->getNumSuccessors()) return false;
    for (unsigned i = edge + 1; i < entry->getNumSuccessors(); i++)
        if (entry->getSuccessor(i) == header) return false;
    auto initial = entry.getSuccessorOperands(edge);
    FloatAttr start;
    if (initial.size() != 1 || initial.isOperandProduced(0) ||
        !matchPattern(initial[0], m_Constant(&start)) || !start.getValue().isPosZero()) return false;
    auto invariant = [&](Value value) {
        return !loop.contains(value.getParentBlock()) && dominance.dominates(value, entry);
    };
    auto canMove = [&](Value value) {
        if (invariant(value)) return true;
        auto select = value.getDefiningOp<arith::SelectOp>();
        return select && llvm::all_of(select->getOperands(), invariant);
    };

    llvm::SmallVector<func::CallOp, 2> loads, frameReads;
    for (Operation &op : *reads) {
        if (auto call = dyn_cast<func::CallOp>(op)) {
            if (calls(call, read) && loads.size() < 2) loads.push_back(call);
            else if (!typed && calls(call, imports.frameRead) && frameReads.size() < 2) frameReads.push_back(call);
            else return false;
        } else if (!isa<cf::BranchOp, arith::ConstantOp, arith::SelectOp, arith::AddFOp, arith::SubFOp,
                        arith::CmpFOp, arith::AndIOp, arith::OrIOp, arith::XOrIOp,
                        tsnet::NumberPackOp, tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op)) return false;
    }
    if (loads.size() != 2 || !readEquality(test.getDestOperands().front(), loads[0].getResult(0), loads[1].getResult(0)))
        return false;
    auto indexOperand = [typed](func::CallOp load) -> Value {
        Value key = load.getOperand(1);
        if (typed) return key;
        auto pack = key.getDefiningOp<tsnet::NumberPackOp>();
        return pack && trueValue(pack->getOperand(1)) ? pack->getOperand(0) : Value{};
    };
    Value first = indexOperand(loads[0]), second = indexOperand(loads[1]);
    if (!first || !second) return false;
    auto index = first.getDefiningOp<arith::AddFOp>();
    auto prior = second.getDefiningOp<arith::SubFOp>();
    if (!index || !prior || index.getFastmath() != arith::FastMathFlags::none ||
        prior.getFastmath() != arith::FastMathFlags::none || prior.getLhs() != index.getResult()) return false;
    Value base = index.getRhs() == count ? index.getLhs() : index.getLhs() == count ? index.getRhs() : Value{};
    if (!base || !canMove(base) || !canMove(prior.getRhs()) || !canMove(compare.getRhs())) return false;

    llvm::SmallVector<Value> inputs;
    if (!receiverOperands(loads[0].getOperand(0), loads[1].getOperand(0), frameReads, invariant, inputs)) return false;
    auto probe = view ? imports.viewPrefix : typed ? imports.typedPrefix :
        frameReads.empty() ? imports.prefix : imports.framePrefix;
    if (!probe) return false;

    for (auto &use : count.getUses())
        if (!loop.contains(use.getOwner()->getBlock()) && !dominance.dominates(exit, use.getOwner()->getBlock()))
            return false;
    auto localUses = [&](Value value) {
        return llvm::all_of(value.getUses(), [&](OpOperand &use) { return loop.contains(use.getOwner()->getBlock()); });
    };
    if (!localUses(join->getArgument(0))) return false;
    for (Block *block : loop.getBlocks())
        for (Operation &op : *block) {
            if (block == header && &op != compare.getOperation() && &op != bound.getOperation() &&
                !isa<arith::SelectOp, arith::ConstantOp>(op)) return false;
            if (!llvm::all_of(op.getResults(), localUses)) return false;
        }

    Location loc = compare.getLoc();
    OpBuilder builder(entry);
    Block *guard = builder.createBlock(header);
    auto move = [&](Value value) {
        return invariant(value) ? value : builder.clone(*value.getDefiningOp())->getResult(0);
    };
    inputs.push_back(move(base));
    inputs.push_back(move(prior.getRhs()));
    inputs.push_back(move(compare.getRhs()));
    Value length = builder.create<func::CallOp>(loc, probe, inputs).getResult(0);
    Value zero = builder.create<arith::ConstantIntOp>(loc, 0, 32);
    Value matched = builder.create<arith::CmpIOp>(loc, arith::CmpIPredicate::sge, length, zero);
    // The signed check keeps the failure sentinel off the success edge.
    // An unsigned conversion exposes the nonnegative count to later proofs.
    Value result = typed
        ? builder.create<arith::UIToFPOp>(loc, count.getType(), length).getResult()
        : builder.create<arith::SIToFPOp>(loc, count.getType(), length).getResult();
    Value merged = exit->addArgument(count.getType(), count.getLoc());
    count.replaceUsesWithIf(merged, [&](OpOperand &use) { return !loop.contains(use.getOwner()->getBlock()); });
    match.getFalseDestOperandsMutable().append(count);
    // The external entry carried a verified +0. Give the fallback that same
    // value, including when the original entrant was a conditional edge.
    Value originalCount = initial[0];
    builder.create<cf::CondBranchOp>(loc, matched, exit, ValueRange{result}, header, ValueRange{originalCount});
    entry->setSuccessor(guard, edge);
    entry.getSuccessorOperands(edge).erase(0, 1);
    return true;
}

struct BytePrefixes final : PassWrapper<BytePrefixes, OperationPass<ModuleOp>> {
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(BytePrefixes)
    StringRef getArgument() const override { return "tsnet-byte-prefixes"; }
    StringRef getDescription() const override { return "Compare in-bounds fixed byte ranges in one operation"; }

    void runOnOperation() override {
        auto module = getOperation();
        auto *context = &getContext();
        auto value = tsnet::ValueType::get(context);
        auto byteArray = tsnet::Uint8ArrayType::get(context);
        auto byteView = tsnet::ByteViewType::get(context);
        auto number = tsnet::NumberType::get(context);
        auto i32 = IntegerType::get(context, 32);
        auto f64 = Float64Type::get(context);
        PrefixImports imports{
            external(module, "__tsnet_index_get_number", {value, number}, {number}),
            external(module, "__tsnet_frame_read_slot", {value, i32, i32}, {value}),
            external(module, "__tsnet_byte_prefix", {value, f64, f64, f64}, {i32}),
            external(module, "__tsnet_frame_byte_prefix", {value, i32, i32, f64, f64, f64}, {i32}),
            external(module, "__tsnet_uint8_read", {byteArray, f64}, {number}),
            external(module, "__tsnet_typed_byte_prefix", {byteArray, f64, f64, f64}, {i32}),
            external(module, "__tsnet_read_byte_view", {byteView, f64}, {number}),
            external(module, "__tsnet_byte_view_prefix", {byteView, f64, f64, f64}, {i32})
        };
        for (auto [read, prefix] : {std::pair{imports.read, imports.prefix},
                                   std::pair{imports.typedRead, imports.typedPrefix},
                                   std::pair{imports.viewRead, imports.viewPrefix}}) {
            if (!read || !prefix) continue;
            versionByteLoops(module, read, [&](CFGLoop &loop, DominanceInfo &dominance) {
                return tryPrefixLoop(loop, dominance, imports, read);
            });
        }
    }
};
} // namespace

void registerForwardByteCopies() { mlir::PassRegistration<ForwardByteCopies>(); }
void registerBytePrefixes() { mlir::PassRegistration<BytePrefixes>(); }

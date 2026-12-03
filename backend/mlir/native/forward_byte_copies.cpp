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
    func::FuncOp read, write, frameRead, copy, frameCopy;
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

bool copiesReadResult(Value stored, Value loaded) {
    if (stored == loaded) return true;
    auto pack = stored.getDefiningOp<tsnet::NumberPackOp>();
    if (!pack) return false;
    auto payload = pack->getOperand(0).getDefiningOp<tsnet::NumberPayloadOp>();
    auto presence = pack->getOperand(1).getDefiningOp<tsnet::NumberDefinedOp>();
    return payload && presence && payload->getOperand(0) == loaded && presence->getOperand(0) == loaded;
}

bool tryCopyLoop(CFGLoop &loop, DominanceInfo &dominance, const CopyImports &imports) {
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
            if (calls(priorProbe, imports.copy) || calls(priorProbe, imports.frameCopy)) return false;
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
            if (calls(call, imports.read) && !read) read = call;
            else if (calls(call, imports.write) && !write) write = call;
            else if (calls(call, imports.frameRead) && frameReads.size() < 2) frameReads.push_back(call);
            else return false;
        } else if (!isa<cf::BranchOp, arith::ConstantOp, arith::SelectOp, arith::AddFOp, arith::SubFOp,
                        tsnet::NumberPackOp, tsnet::NumberPayloadOp, tsnet::NumberDefinedOp>(op)) return false;
    }
    if (!read || !write || !read->isBeforeInBlock(write) ||
        !copiesReadResult(write.getOperand(2), read.getResult(0))) return false;
    auto destinationIndex = write.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
    auto sourceIndex = read.getOperand(1).getDefiningOp<tsnet::NumberPackOp>();
    if (!destinationIndex || destinationIndex->getOperand(0) != index ||
        destinationIndex->getOperand(1) != present || !sourceIndex ||
        !trueValue(sourceIndex->getOperand(1))) return false;
    auto previous = sourceIndex->getOperand(0).getDefiningOp<arith::SubFOp>();
    if (!previous || previous.getFastmath() != arith::FastMathFlags::none ||
        previous.getLhs() != selected.getResult() || !canMove(previous.getRhs())) return false;

    func::FuncOp probe = imports.copy;
    llvm::SmallVector<Value> inputs;
    Value receiver = write.getOperand(0);
    if (frameReads.empty()) {
        if (receiver != read.getOperand(0) || !invariant(receiver)) return false;
        inputs.push_back(receiver);
    } else {
        auto from = read.getOperand(0).getDefiningOp<func::CallOp>();
        auto to = receiver.getDefiningOp<func::CallOp>();
        if (!imports.frameCopy || !llvm::is_contained(frameReads, from) || !llvm::is_contained(frameReads, to) ||
            (from == to && frameReads.size() != 1) || !llvm::equal(from.getOperands(), to.getOperands()) ||
            !llvm::all_of(to.getOperands(), invariant)) return false;
        probe = imports.frameCopy;
        inputs.append(to.operand_begin(), to.operand_end());
    }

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
        CopyImports imports{
            external(module, "__tsnet_index_get_number", {value, number}, {number}),
            external(module, "__tsnet_index_set_number_key", {value, number, number}, {}),
            external(module, "__tsnet_frame_read_slot", {value, i32, i32}, {value}),
            external(module, "__tsnet_try_forward_byte_copy", {value, f64, i1, f64, f64}, {i1}),
            external(module, "__tsnet_try_frame_forward_byte_copy", {value, i32, i32, f64, i1, f64, f64}, {i1})
        };
        if (!imports.read || !imports.write || !imports.copy) return;
        for (func::FuncOp function : module.getOps<func::FuncOp>()) {
            if (function.isExternal() || function.getBody().hasOneBlock()) continue;
            auto store = function.walk([&](func::CallOp call) {
                return calls(call, imports.write) ? WalkResult::interrupt() : WalkResult::advance();
            });
            if (!store.wasInterrupted()) continue;
            DominanceInfo dominance(function);
            CFGLoopInfo loops(dominance.getDomTree(&function.getBody()));
            llvm::SmallVector<CFGLoop *> work(loops.begin(), loops.end());
            while (!work.empty()) {
                auto *loop = work.pop_back_val();
                if (loop->isInnermost()) {
                    if (tryCopyLoop(*loop, dominance, imports)) break;
                } else work.append(loop->begin(), loop->end());
            }
        }
    }
};
} // namespace

void registerForwardByteCopies() { mlir::PassRegistration<ForwardByteCopies>(); }

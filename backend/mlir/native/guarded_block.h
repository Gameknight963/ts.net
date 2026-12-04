#pragma once

#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/IRMapping.h"
#include "llvm/ADT/STLExtras.h"
#include "llvm/ADT/SmallVector.h"

namespace tsnet {

// Rejoin a guarded clone with every SSA value used after the original range.
inline void joinGuardedBlock(mlir::Block *ordinary, mlir::Block *fast, mlir::Block *join,
                            mlir::IRMapping &mapping, mlir::OpBuilder &builder, mlir::Location location) {
    llvm::SmallVector<mlir::Value> ordinaryResults, fastResults;
    for (mlir::Operation &operation : *ordinary) {
        for (mlir::Value result : operation.getResults()) {
            auto escapes = [ordinary](mlir::OpOperand &use) { return use.getOwner()->getBlock() != ordinary; };
            if (!llvm::any_of(result.getUses(), escapes)) continue;
            mlir::Value merged = join->addArgument(result.getType(), result.getLoc());
            result.replaceUsesWithIf(merged, escapes);
            ordinaryResults.push_back(result);
            fastResults.push_back(mapping.lookup(result));
        }
    }
    builder.setInsertionPointToEnd(fast);
    builder.create<mlir::cf::BranchOp>(location, join, fastResults);
    builder.setInsertionPointToEnd(ordinary);
    builder.create<mlir::cf::BranchOp>(location, join, ordinaryResults);
}

} // namespace tsnet

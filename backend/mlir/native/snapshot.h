#pragma once
#include "mlir/IR/BuiltinOps.h"
#include <string>

// A copied emission snapshot, not an independently optimized representation.
std::string tsnetSnapshot(mlir::ModuleOp module);

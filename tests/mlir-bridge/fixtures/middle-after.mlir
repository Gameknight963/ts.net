module {
  func.func private @data() -> memref<?xf64>
  func.func @sum(%arg0: memref<?xf64>, %arg1: index) -> f64 {
    %c0 = arith.constant 0 : index
    %c1 = arith.constant 1 : index
    %cst = arith.constant 0.000000e+00 : f64
    cf.br ^bb1(%c0, %cst : index, f64)
  ^bb1(%0: index, %1: f64):  // 2 preds: ^bb0, ^bb4
    %2 = arith.cmpi slt, %0, %arg1 : index
    cf.cond_br %2, ^bb2(%c0, %1 : index, f64), ^bb5(%1 : f64)
  ^bb2(%3: index, %4: f64):  // 2 preds: ^bb1, ^bb3
    %dim = memref.dim %arg0, %c0 : memref<?xf64>
    %5 = arith.cmpi slt, %3, %dim : index
    cf.cond_br %5, ^bb3, ^bb4(%4 : f64)
  ^bb3:  // pred: ^bb2
    %6 = memref.load %arg0[%3] : memref<?xf64>
    %7 = arith.addf %4, %6 : f64
    %8 = arith.addi %3, %c1 : index
    cf.br ^bb2(%8, %7 : index, f64)
  ^bb4(%9: f64):  // pred: ^bb2
    %10 = arith.addi %0, %c1 : index
    cf.br ^bb1(%10, %9 : index, f64)
  ^bb5(%11: f64):  // pred: ^bb1
    return %11 : f64
  }
  func.func @work() -> f64 {
    %cst = arith.constant 0.000000e+00 : f64
    %c1 = arith.constant 1 : index
    %c0 = arith.constant 0 : index
    %c100 = arith.constant 100 : index
    %0 = call @data() : () -> memref<?xf64>
    cf.br ^bb1(%c0, %cst : index, f64)
  ^bb1(%1: index, %2: f64):  // 2 preds: ^bb0, ^bb4
    %3 = arith.cmpi slt, %1, %c100 : index
    cf.cond_br %3, ^bb2(%c0, %2 : index, f64), ^bb5(%2 : f64)
  ^bb2(%4: index, %5: f64):  // 2 preds: ^bb1, ^bb3
    %dim = memref.dim %0, %c0 : memref<?xf64>
    %6 = arith.cmpi slt, %4, %dim : index
    cf.cond_br %6, ^bb3, ^bb4(%5 : f64)
  ^bb3:  // pred: ^bb2
    %7 = memref.load %0[%4] : memref<?xf64>
    %8 = arith.addf %5, %7 : f64
    %9 = arith.addi %4, %c1 : index
    cf.br ^bb2(%9, %8 : index, f64)
  ^bb4(%10: f64):  // pred: ^bb2
    %11 = arith.addi %1, %c1 : index
    cf.br ^bb1(%11, %10 : index, f64)
  ^bb5(%12: f64):  // pred: ^bb1
    return %12 : f64
  }
}

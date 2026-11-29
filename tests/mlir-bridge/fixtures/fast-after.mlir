module {
  func.func @kernel(%arg0: f64, %arg1: f64) -> f64 {
    %cst = arith.constant 0.000000e+00 : f64
    %cst_0 = arith.constant 1.000000e+00 : f64
    cf.br ^bb1(%cst, %arg1 : f64, f64)
  ^bb1(%0: f64, %1: f64):  // 2 preds: ^bb0, ^bb2
    %2 = arith.cmpf olt, %0, %arg0 : f64
    cf.cond_br %2, ^bb2, ^bb3(%1 : f64)
  ^bb2:  // pred: ^bb1
    %3 = arith.addf %1, %0 : f64
    %4 = arith.addf %0, %cst_0 : f64
    cf.br ^bb1(%4, %3 : f64, f64)
  ^bb3(%5: f64):  // pred: ^bb1
    return %5 : f64
  }
  func.func @work() -> f64 {
    %cst = arith.constant 1.000000e+05 : f64
    %cst_0 = arith.constant 0.000000e+00 : f64
    %cst_1 = arith.constant 1.000000e+00 : f64
    cf.br ^bb1(%cst_0, %cst_0 : f64, f64)
  ^bb1(%0: f64, %1: f64):  // 2 preds: ^bb0, ^bb2
    %2 = arith.cmpf olt, %0, %cst : f64
    cf.cond_br %2, ^bb2, ^bb3(%1 : f64)
  ^bb2:  // pred: ^bb1
    %3 = arith.addf %1, %0 : f64
    %4 = arith.addf %0, %cst_1 : f64
    cf.br ^bb1(%4, %3 : f64, f64)
  ^bb3(%5: f64):  // pred: ^bb1
    return %5 : f64
  }
}

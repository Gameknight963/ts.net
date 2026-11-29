module {
  func.func private @text_equal(!poc.string, !poc.string) -> i1
  func.func private @text_length(!poc.string) -> f64
  func.func @transition(%arg0: !poc.string) -> !poc.string {
    %0 = "poc.string"() {value = "zero"} : () -> !poc.string
    %1 = "poc.string"() {value = "one"} : () -> !poc.string
    %2 = "poc.string"() {value = "two"} : () -> !poc.string
    %3 = "poc.string"() {value = "three"} : () -> !poc.string
    %4 = "poc.string"() {value = "four"} : () -> !poc.string
    %5 = "poc.string"() {value = "five"} : () -> !poc.string
    %6 = "poc.string"() {value = "six"} : () -> !poc.string
    %7 = "poc.string"() {value = "seven"} : () -> !poc.string
    %8 = "poc.string"() {value = "eight"} : () -> !poc.string
    %9 = "poc.string"() {value = "nine"} : () -> !poc.string
    %10 = "poc.string"() {value = "ten"} : () -> !poc.string
    %11 = "poc.string"() {value = "eleven"} : () -> !poc.string
    %12 = "poc.string"() {value = "twelve"} : () -> !poc.string
    %13 = "poc.string"() {value = "thirteen"} : () -> !poc.string
    %14 = "poc.string"() {value = "fourteen"} : () -> !poc.string
    %15 = "poc.string"() {value = "fifteen"} : () -> !poc.string
    %16 = call @text_equal(%arg0, %0) : (!poc.string, !poc.string) -> i1
    cf.cond_br %16, ^bb1, ^bb2
  ^bb1:  // pred: ^bb0
    return %1 : !poc.string
  ^bb2:  // pred: ^bb0
    %17 = call @text_equal(%arg0, %1) : (!poc.string, !poc.string) -> i1
    cf.cond_br %17, ^bb3, ^bb4
  ^bb3:  // pred: ^bb2
    return %2 : !poc.string
  ^bb4:  // pred: ^bb2
    %18 = call @text_equal(%arg0, %2) : (!poc.string, !poc.string) -> i1
    cf.cond_br %18, ^bb5, ^bb6
  ^bb5:  // pred: ^bb4
    return %3 : !poc.string
  ^bb6:  // pred: ^bb4
    %19 = call @text_equal(%arg0, %3) : (!poc.string, !poc.string) -> i1
    cf.cond_br %19, ^bb7, ^bb8
  ^bb7:  // pred: ^bb6
    return %4 : !poc.string
  ^bb8:  // pred: ^bb6
    %20 = call @text_equal(%arg0, %4) : (!poc.string, !poc.string) -> i1
    cf.cond_br %20, ^bb9, ^bb10
  ^bb9:  // pred: ^bb8
    return %5 : !poc.string
  ^bb10:  // pred: ^bb8
    %21 = call @text_equal(%arg0, %5) : (!poc.string, !poc.string) -> i1
    cf.cond_br %21, ^bb11, ^bb12
  ^bb11:  // pred: ^bb10
    return %6 : !poc.string
  ^bb12:  // pred: ^bb10
    %22 = call @text_equal(%arg0, %6) : (!poc.string, !poc.string) -> i1
    cf.cond_br %22, ^bb13, ^bb14
  ^bb13:  // pred: ^bb12
    return %7 : !poc.string
  ^bb14:  // pred: ^bb12
    %23 = call @text_equal(%arg0, %7) : (!poc.string, !poc.string) -> i1
    cf.cond_br %23, ^bb15, ^bb16
  ^bb15:  // pred: ^bb14
    return %8 : !poc.string
  ^bb16:  // pred: ^bb14
    %24 = call @text_equal(%arg0, %8) : (!poc.string, !poc.string) -> i1
    cf.cond_br %24, ^bb17, ^bb18
  ^bb17:  // pred: ^bb16
    return %9 : !poc.string
  ^bb18:  // pred: ^bb16
    %25 = call @text_equal(%arg0, %9) : (!poc.string, !poc.string) -> i1
    cf.cond_br %25, ^bb19, ^bb20
  ^bb19:  // pred: ^bb18
    return %10 : !poc.string
  ^bb20:  // pred: ^bb18
    %26 = call @text_equal(%arg0, %10) : (!poc.string, !poc.string) -> i1
    cf.cond_br %26, ^bb21, ^bb22
  ^bb21:  // pred: ^bb20
    return %11 : !poc.string
  ^bb22:  // pred: ^bb20
    %27 = call @text_equal(%arg0, %11) : (!poc.string, !poc.string) -> i1
    cf.cond_br %27, ^bb23, ^bb24
  ^bb23:  // pred: ^bb22
    return %12 : !poc.string
  ^bb24:  // pred: ^bb22
    %28 = call @text_equal(%arg0, %12) : (!poc.string, !poc.string) -> i1
    cf.cond_br %28, ^bb25, ^bb26
  ^bb25:  // pred: ^bb24
    return %13 : !poc.string
  ^bb26:  // pred: ^bb24
    %29 = call @text_equal(%arg0, %13) : (!poc.string, !poc.string) -> i1
    cf.cond_br %29, ^bb27, ^bb28
  ^bb27:  // pred: ^bb26
    return %14 : !poc.string
  ^bb28:  // pred: ^bb26
    %30 = call @text_equal(%arg0, %14) : (!poc.string, !poc.string) -> i1
    cf.cond_br %30, ^bb29, ^bb30
  ^bb29:  // pred: ^bb28
    return %15 : !poc.string
  ^bb30:  // pred: ^bb28
    %31 = call @text_equal(%arg0, %15) : (!poc.string, !poc.string) -> i1
    cf.cond_br %31, ^bb31, ^bb32
  ^bb31:  // pred: ^bb30
    return %0 : !poc.string
  ^bb32:  // pred: ^bb30
    return %0 : !poc.string
  }
  func.func @work() -> f64 {
    %cst = arith.constant 2.000000e+05 : f64
    %cst_0 = arith.constant 1.000000e+00 : f64
    %cst_1 = arith.constant 0.000000e+00 : f64
    %0 = "poc.string"() {value = "zero"} : () -> !poc.string
    cf.br ^bb1(%0, %cst_1, %cst_1 : !poc.string, f64, f64)
  ^bb1(%1: !poc.string, %2: f64, %3: f64):  // 2 preds: ^bb0, ^bb2
    %4 = arith.cmpf olt, %2, %cst : f64
    cf.cond_br %4, ^bb2, ^bb3(%3 : f64)
  ^bb2:  // pred: ^bb1
    %5 = call @transition(%1) : (!poc.string) -> !poc.string
    %6 = call @text_length(%5) : (!poc.string) -> f64
    %7 = arith.addf %3, %6 : f64
    %8 = arith.addf %2, %cst_0 : f64
    cf.br ^bb1(%5, %8, %7 : !poc.string, f64, f64)
  ^bb3(%9: f64):  // pred: ^bb1
    return %9 : f64
  }
}

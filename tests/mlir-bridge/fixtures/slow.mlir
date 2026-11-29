module {
  func.func private @text_equal(!poc.string, !poc.string) -> i1
  func.func private @text_length(!poc.string) -> f64
  func.func @transition(%key: !poc.string) -> !poc.string {
    %s0 = "poc.string"() {value = "zero"} : () -> !poc.string
    %s1 = "poc.string"() {value = "one"} : () -> !poc.string
    %s2 = "poc.string"() {value = "two"} : () -> !poc.string
    %s3 = "poc.string"() {value = "three"} : () -> !poc.string
    %s4 = "poc.string"() {value = "four"} : () -> !poc.string
    %s5 = "poc.string"() {value = "five"} : () -> !poc.string
    %s6 = "poc.string"() {value = "six"} : () -> !poc.string
    %s7 = "poc.string"() {value = "seven"} : () -> !poc.string
    %s8 = "poc.string"() {value = "eight"} : () -> !poc.string
    %s9 = "poc.string"() {value = "nine"} : () -> !poc.string
    %s10 = "poc.string"() {value = "ten"} : () -> !poc.string
    %s11 = "poc.string"() {value = "eleven"} : () -> !poc.string
    %s12 = "poc.string"() {value = "twelve"} : () -> !poc.string
    %s13 = "poc.string"() {value = "thirteen"} : () -> !poc.string
    %s14 = "poc.string"() {value = "fourteen"} : () -> !poc.string
    %s15 = "poc.string"() {value = "fifteen"} : () -> !poc.string
    cf.br ^test0
  ^test0:
    %eq0 = func.call @text_equal(%key, %s0) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq0, ^return0, ^test1
  ^return0:
    return %s1 : !poc.string
  ^test1:
    %eq1 = func.call @text_equal(%key, %s1) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq1, ^return1, ^test2
  ^return1:
    return %s2 : !poc.string
  ^test2:
    %eq2 = func.call @text_equal(%key, %s2) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq2, ^return2, ^test3
  ^return2:
    return %s3 : !poc.string
  ^test3:
    %eq3 = func.call @text_equal(%key, %s3) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq3, ^return3, ^test4
  ^return3:
    return %s4 : !poc.string
  ^test4:
    %eq4 = func.call @text_equal(%key, %s4) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq4, ^return4, ^test5
  ^return4:
    return %s5 : !poc.string
  ^test5:
    %eq5 = func.call @text_equal(%key, %s5) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq5, ^return5, ^test6
  ^return5:
    return %s6 : !poc.string
  ^test6:
    %eq6 = func.call @text_equal(%key, %s6) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq6, ^return6, ^test7
  ^return6:
    return %s7 : !poc.string
  ^test7:
    %eq7 = func.call @text_equal(%key, %s7) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq7, ^return7, ^test8
  ^return7:
    return %s8 : !poc.string
  ^test8:
    %eq8 = func.call @text_equal(%key, %s8) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq8, ^return8, ^test9
  ^return8:
    return %s9 : !poc.string
  ^test9:
    %eq9 = func.call @text_equal(%key, %s9) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq9, ^return9, ^test10
  ^return9:
    return %s10 : !poc.string
  ^test10:
    %eq10 = func.call @text_equal(%key, %s10) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq10, ^return10, ^test11
  ^return10:
    return %s11 : !poc.string
  ^test11:
    %eq11 = func.call @text_equal(%key, %s11) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq11, ^return11, ^test12
  ^return11:
    return %s12 : !poc.string
  ^test12:
    %eq12 = func.call @text_equal(%key, %s12) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq12, ^return12, ^test13
  ^return12:
    return %s13 : !poc.string
  ^test13:
    %eq13 = func.call @text_equal(%key, %s13) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq13, ^return13, ^test14
  ^return13:
    return %s14 : !poc.string
  ^test14:
    %eq14 = func.call @text_equal(%key, %s14) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq14, ^return14, ^test15
  ^return14:
    return %s15 : !poc.string
  ^test15:
    %eq15 = func.call @text_equal(%key, %s15) : (!poc.string, !poc.string) -> i1
    cf.cond_br %eq15, ^return15, ^default
  ^return15:
    return %s0 : !poc.string
  ^default:
    return %s0 : !poc.string
  }
  func.func @work() -> f64 {
    %initial = "poc.string"() {value = "zero"} : () -> !poc.string
    %zero = arith.constant 0.0 : f64
    %one = arith.constant 1.0 : f64
    %count = arith.constant 200000.0 : f64
    cf.br ^loop(%initial, %zero, %zero : !poc.string, f64, f64)
  ^loop(%key: !poc.string, %i: f64, %sum: f64):
    %more = arith.cmpf olt, %i, %count : f64
    cf.cond_br %more, ^body, ^done(%sum : f64)
  ^body:
    %nextKey = func.call @transition(%key) : (!poc.string) -> !poc.string
    %length = func.call @text_length(%nextKey) : (!poc.string) -> f64
    %nextSum = arith.addf %sum, %length : f64
    %nextI = arith.addf %i, %one : f64
    cf.br ^loop(%nextKey, %nextI, %nextSum : !poc.string, f64, f64)
  ^done(%result: f64):
    return %result : f64
  }
}

module {
  func.func private @initialize(%p: memref<1xf64>, %value: f64) {
    %zero = arith.constant 0 : index
    memref.store %value, %p[%zero] : memref<1xf64>
    return
  }
  func.func private @construct_read(%value: f64) -> f64 {
    %zero = arith.constant 0 : index
    %p = memref.alloca() : memref<1xf64>
    func.call @initialize(%p, %value) : (memref<1xf64>, f64) -> ()
    %result = memref.load %p[%zero] : memref<1xf64>
    return %result : f64
  }
  func.func @kernel(%count: f64, %offset: f64) -> f64 {
    %zero = arith.constant 0.0 : f64
    %one = arith.constant 1.0 : f64
    cf.br ^loop(%zero, %offset : f64, f64)
  ^loop(%i: f64, %sum: f64):
    %more = arith.cmpf olt, %i, %count : f64
    cf.cond_br %more, ^body, ^done(%sum : f64)
  ^body:
    %value = func.call @construct_read(%i) : (f64) -> f64
    %nextSum = arith.addf %sum, %value : f64
    %nextI = arith.addf %i, %one : f64
    cf.br ^loop(%nextI, %nextSum : f64, f64)
  ^done(%result: f64):
    return %result : f64
  }
  func.func @work() -> f64 {
    %count = arith.constant 100000.0 : f64
    %offset = arith.constant 0.0 : f64
    %result = func.call @kernel(%count, %offset) : (f64, f64) -> f64
    return %result : f64
  }
}

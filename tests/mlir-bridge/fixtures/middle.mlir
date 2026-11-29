module {
  func.func private @data() -> memref<?xf64>
  func.func @sum(%data: memref<?xf64>, %passes: index) -> f64 {
    %zero = arith.constant 0 : index
    %one = arith.constant 1 : index
    %sumZero = arith.constant 0.0 : f64
    cf.br ^outer(%zero, %sumZero : index, f64)
  ^outer(%pass: index, %total: f64):
    %morePasses = arith.cmpi slt, %pass, %passes : index
    cf.cond_br %morePasses, ^start, ^done(%total : f64)
  ^start:
    cf.br ^inner(%zero, %total : index, f64)
  ^inner(%i: index, %acc: f64):
    %length = memref.dim %data, %zero : memref<?xf64>
    %more = arith.cmpi slt, %i, %length : index
    cf.cond_br %more, ^body, ^nextPass(%acc : f64)
  ^body:
    %value = memref.load %data[%i] : memref<?xf64>
    %nextSum = arith.addf %acc, %value : f64
    %nextI = arith.addi %i, %one : index
    cf.br ^inner(%nextI, %nextSum : index, f64)
  ^nextPass(%sum: f64):
    %next = arith.addi %pass, %one : index
    cf.br ^outer(%next, %sum : index, f64)
  ^done(%result: f64):
    return %result : f64
  }
  func.func @work() -> f64 {
    %data = func.call @data() : () -> memref<?xf64>
    %passes = arith.constant 100 : index
    %result = func.call @sum(%data, %passes) : (memref<?xf64>, index) -> f64
    return %result : f64
  }
}

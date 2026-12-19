function readBitwiseIndex(index: number): number {
  const values: number[] = [];
  values[0] = 11;
  values[3] = -4;
  values[-1] = 5;
  values[0.5] = 6;
  return values[index | 0] | 0;
}

function readFractionalIndex(): number {
  const values: number[] = [];
  values[0.5] = 6;
  return values[0.5] | 0;
}

function readRawIndex(index: number): number {
  const values: number[] = [];
  values[0.5] = 6;
  return values[index] | 0;
}

console.log(0, readBitwiseIndex(0));
console.log(1, readBitwiseIndex(1));
console.log(3, readBitwiseIndex(3));
console.log(-1, readBitwiseIndex(-1));
console.log(0.5, readBitwiseIndex(0.5));
console.log(0 / 0, readBitwiseIndex(0 / 0));
console.log(readFractionalIndex());
console.log(readRawIndex(0.5), readRawIndex(0 / 0));

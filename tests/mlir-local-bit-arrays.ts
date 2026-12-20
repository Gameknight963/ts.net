function bits(length: number): number {
  const words: number[] = [];
  for (let i = 0; i < length; i++) words[i] = -1;
  let sum = 0;
  for (let i = 0; i < length * 32; i++) {
    sum += (words[i >> 5] >>> i) & 1;
    words[i >> 5] ^= 1 << i;
  }
  return sum + words.length;
}

function sparseBits(): number {
  const words: number[] = [];
  words[3] = 7;
  words[-1] = 9;
  words[1.5] = 11;
  const nan = 0 / 0;
  words[nan] = 13;
  words[4294967295] = 15;
  words[-1 >>> 0] = 17;
  return ((words[0] | 0) + (words[1] | 0) + (words[3] | 0) +
    (words[-1] | 0) + (words[1.5] | 0) + (words[nan] | 0) +
    (words[4294967295] | 0) + (words[-1 >>> 0] | 0)) + words.length;
}

function visibleNumber(): number {
  const values: number[] = [];
  values[0] = 1.5;
  return values[0];
}

function escapedNumber(): number {
  const values: number[] = [];
  values[0] = 1.5;
  const alias = values;
  return alias[0];
}

function observedAssignment(): number {
  const values: number[] = [];
  const assigned = (values[0] = 1.5);
  return assigned + (values[0] | 0);
}

function capturedNumber(): number {
  const values: number[] = [];
  values[0] = 1.5;
  const read = (): number => values[0];
  return read();
}

console.log(bits(5), sparseBits(), visibleNumber(), escapedNumber(),
  observedAssignment(), capturedNumber());

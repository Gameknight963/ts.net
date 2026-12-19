function exercise(size: number): number {
  const high = [];
  const low = [];
  for (let i = 0; i < size; i++) {
    high[i] = -1;
    low[i] = i;
  }
  let result = 0;
  for (let i = 0; i < size; i++) {
    result += (high[i] >>> i) & 1;
    low[i] ^= 1 << i;
    high[i] |= low[i];
    result += high[i] & 7;
  }
  return result;
}

function holes(): number {
  const values = [];
  values[2] = 5;
  return values.length * 100 + (values[0] === undefined ? 10 : 0) +
    (values[1] === undefined ? 1 : 0) + values[2];
}

console.log(exercise(0), exercise(6), holes());

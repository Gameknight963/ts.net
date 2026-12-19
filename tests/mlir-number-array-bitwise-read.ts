function bits(values: number[], key: number): number {
  return values[key] | 0;
}
function mixed(values: number[], key: number): number {
  const value: number = values[key];
  return value + (value | 0);
}

const values: number[] = [1.5, -2.75, 0 / 0, 1 / 0, 4294967297];
values[-1] = 17.5;
values[0.5] = -9.5;
values[7] = -2147483649;
for (let i = -2; i <= 8; i++) console.log(i, bits(values, i));
console.log(0.5, bits(values, 0.5));
console.log(0 / 0, bits(values, 0 / 0));
console.log('mixed', mixed(values, 0));
let key = 0;
const first: number = bits(values, key++);
values[0] = 99;
console.log('snapshot', first, key, bits(values, 0));

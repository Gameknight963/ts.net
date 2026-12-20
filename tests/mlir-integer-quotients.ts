function signed(value: number): number {
  return ((value | 0) / 8) | 0;
}

function unsigned(value: number): number {
  return ((value >>> 0) / 8) | 0;
}

function signedLargeDivisor(value: number): number {
  return ((value | 0) / 2147483648) | 0;
}

function unsignedLargeDivisor(value: number): number {
  return ((value >>> 0) / 2147483648) | 0;
}

function nonPowerDivisor(value: number): number {
  return ((value | 0) / 7) | 0;
}

function ordinary(value: number): number {
  return (value / 8) | 0;
}

function report(value: number): void {
  console.log(signed(value), unsigned(value), signedLargeDivisor(value),
    unsignedLargeDivisor(value), nonPowerDivisor(value), ordinary(value));
}

report(-2147483648);
report(-9);
report(-8);
report(-7);
report(-1);
report(-0);
report(0);
report(1);
report(7);
report(8);
report(2147483647);
report(4294967295);
report(0 / 0);
report(1 / 0);
report(3.75);

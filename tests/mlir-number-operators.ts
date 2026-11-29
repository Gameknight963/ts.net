export {};
function bitwise(value: number, count: number): number {
    console.log(value & count);
    console.log(value | count);
    console.log(value ^ count);
    console.log(~value);
    console.log(value << count);
    console.log(value >> count);
    console.log(value >>> count);
    return 0;
}
function arithmetic(value: number, exponent: number): number {
    console.log(value % exponent);
    console.log(value ** exponent);
    return 0;
}
function compound(): number {
    let x = -1;
    x >>>= 0;
    console.log(x);
    x = 8;
    x >>= (x = 1);
    console.log(x);
    x = 3;
    x <<= (x = 2);
    console.log(x);
    x = 7;
    x &= (x = 3);
    console.log(x);
    x |= 8;
    x ^= 2;
    console.log(x);
    x %= 5;
    x **= 3;
    return x;
}
bitwise(-1, 0);
bitwise(-1, -1);
bitwise(2147483648, 32);
bitwise(4294967297, 33);
bitwise(12.75, -34.5);
bitwise(0 / 0, 1 / 0);
bitwise(1 / 0, 0 / 0);
bitwise(-0, 31);
arithmetic(-5, 2);
arithmetic(5, -2);
arithmetic(0 / 0, 0);
arithmetic(-1, 1 / 0);
arithmetic(-0, -3);
arithmetic(-0, 3);
arithmetic(1 / 0, 2);
console.log(1 / (-0 % 2));
console.log(compound());

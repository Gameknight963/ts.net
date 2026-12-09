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

function bitwiseRoundtrip(value: number, count: number): number {
    return ((value >>> count) ^ (value << count)) | ~(value & count);
}
console.log(bitwiseRoundtrip(-1, 0));
console.log(bitwiseRoundtrip(-2147483648, 1));
console.log(bitwiseRoundtrip(4294967295, 31));
console.log(bitwiseRoundtrip(0 / 0, 1 / 0));

function blockType(dynamicCost: number, fixedCost: number): number {
    return 1 + +(dynamicCost < fixedCost);
}

function booleanOperands(input: boolean): number {
    console.log(+input, 1 / -input, ~input);
    return +input;
}

console.log(blockType(8, 9), blockType(8, 8), blockType(9, 8));
booleanOperands(true);
booleanOperands(false);

function countTerminators(): number {
    const data = new Uint8Array([97, 98, 0, 33]);
    let index = 0;
    let remaining = 1;
    for (; remaining > 0; remaining -= !data[index++] as unknown as number) {}
    const counts: number[] = [4];
    counts[0] *= (data[index] === 33) as unknown as number;
    return index * 10 + counts[0];
}
console.log(countTerminators(), 9 - (true as unknown as number), -(false as unknown as number));

function countFlags(first: boolean, second: boolean, third: boolean): number {
    return (first as unknown as number) + (second as unknown as number) + (third as unknown as number);
}

function addFlag(value: number, flag: boolean): number {
    value += flag as unknown as number;
    return value;
}

function showFlag(flag: boolean, prefix: boolean): string {
    if (prefix) return "flag=" + (flag as unknown as number);
    return (flag as unknown as number) + "=flag";
}

function addOptionalFlag(flag?: boolean): number {
    return (flag as unknown as number) + 1;
}

for (let mask = 0; mask < 8; mask++) {
    console.log(countFlags(!!(mask & 1), !!(mask & 2), !!(mask & 4)));
}
console.log(addFlag(8, true), addFlag(8, false), addOptionalFlag(), addOptionalFlag(true));
console.log(showFlag(true, true), showFlag(false, false));

console.log(+new Date(1.9), +new Date(-1.9), 1 / +new Date(-0.9));
console.log(+new Date(8640000000000000), +new Date(8640000000000001), +new Date(Infinity));
console.log(+new Date("1970-01-01T00:00:01.234Z"), +new Date("not a date"));
console.log((new Date(1234) as unknown as number) / 1000);
console.log(Math.floor(1.9), Math.floor(-1.1), 1 / Math.floor(-0), Math.floor(NaN));
const epochBefore = Date.now();
const currentDate = +new Date();
const epochAfter = Date.now();
console.log(epochBefore > 0, currentDate >= epochBefore, currentDate <= epochAfter);

function signedLoop(count: number): number {
    let state = -2147483648;
    let total = 0;
    for (let i = 0; i < count; ++i) {
        total += state;
        state = state ^ 17;
    }
    return total + state;
}

function mixedLoop(count: number, useNegativeZero: boolean): number {
    let state = useNegativeZero ? -0 : 0.5;
    let total = 0;
    for (let i = 0; i < count; ++i) {
        total += 1 / state;
        state = state ^ 3;
    }
    return count === 0 ? 1 / state : total;
}

console.log(signedLoop(0), signedLoop(3));
console.log(mixedLoop(0, true), mixedLoop(1, true), mixedLoop(2, false));

function closedFlag(flag: boolean | number): string {
    if ((flag as unknown as number) < 1 && 0 >= (flag as unknown as number)) return "off";
    return typeof flag === "boolean" ? "on" : "missing";
}

function closedFlagFromOptional(flag?: boolean): string {
    return closedFlag(flag as boolean);
}

function closedSize(size: number | boolean): number {
    return (size as number) * 2;
}

console.log(closedFlag(true), closedFlag(false), closedFlagFromOptional(), closedSize(21));

export {};

function writePrefix(limit: number): number {
    const values: number[] = new Array<number>(2).fill(9);
    values[2] = 9;
    const end = limit;
    for (let i = 0; i < end; i++) values[i] = (i - i) / (i - 1);
    console.log(values.length, 1 / values[0], values[1], values[2], values[3]);
    return values.length;
}

writePrefix(2);
writePrefix(4);

function writeSparsePrefix(limit: number): number {
    const values: number[] = new Array<number>(5000);
    for (let i = 0; i < limit; i++) values[i] = i;
    console.log(values.length, values[4096], values[4097]);
    return values.length;
}

function writeMissingValues(limit: number): number {
    const values: number[] = new Array<number>(2).fill(5);
    const missing: number[] = new Array<number>(1);
    for (let i = 0; i < limit; i++) values[i] = missing[0];
    console.log(values.length, values[0], values[1]);
    return values.length;
}

writeSparsePrefix(4097);
writeMissingValues(2);

const ends: number[] = [];
console.log(ends.pop(), ends.push());
for (let i = 0; i < 4; i++) ends.push(i);
console.log(ends.push(10, ends.push(20), -0), ends.length, 1 / ends.pop()!, ends.pop());
// @ts-expect-error JavaScript evaluates arguments even though pop ignores them.
console.log(ends.pop(ends.push(30)), ends.length);

const filledPrefix: number[] = new Array<number>(65537).fill(5);
console.log(filledPrefix.pop());
filledPrefix[65537] = 9;
console.log(filledPrefix[65536], filledPrefix.length);

const overflowing: number[] = new Array<number>(4294967294);
try { overflowing.push(3, 4, 5); }
catch { console.log(overflowing.length, overflowing[4294967294], overflowing[4294967295], overflowing[4294967296]); }

const overlap: (number | undefined)[] = [1, , -0, 4, 5];
const copied = overlap.copyWithin(1, 0, 4);
console.log(overlap[1], copied[2], 1 / overlap[3]!, copied[4]);
copied.copyWithin(0, -2);
console.log(1 / overlap[0]!, overlap[1]);
copied.copyWithin(1, 0, NaN);
console.log(overlap[1]);
copied.copyWithin(1, 0, overlap[99]);
console.log(1 / overlap[1]!, overlap[2]);

const sparseCopy: number[] = new Array<number>(65537).fill(5);
sparseCopy[65538] = 9;
sparseCopy.copyWithin(65536, 65537, 65538);
console.log(sparseCopy[65536], sparseCopy[65538], sparseCopy.length);
sparseCopy.copyWithin(65537, 65535, 65537);
console.log(sparseCopy[65537], sparseCopy[65538]);

const values: number[] = new Array<number>(2).fill(0);
const alias = values;
alias[1.5] = 5;
alias[alias[99]] = 7;
alias[4294967295] = 9;
alias[NaN] = 11;
const filled = alias.fill((alias[5] = 12));
console.log(values.length, values[4], values[5], values[1.5]);
console.log(values[values[99]], values[4294967295], values[NaN]);
filled[0] = -0;
console.log(alias[0]);
filled[4294967294] = 20;
console.log(values.length, values[4294967293], values[4294967294], values[4294967295]);

function absent(): number | undefined { return; }
const empty: number[] = new Array<number>();
const single: (number | undefined)[] = new Array<number | undefined>(absent());
const literal: (number | undefined)[] = [3, , 7];
const optional: (number | undefined)[] = new Array<number | undefined>(2).fill(4);
optional[1] = undefined;
console.log(empty.length, single.length, single[0]);
console.log(literal.length, literal[0], literal[1], literal[2]);
console.log(optional[0], optional[1]);

const sparse: (number | undefined)[] = new Array<number | undefined>(70000).fill(4);
sparse[68000] = undefined;
sparse[4096] = 10;
console.log(sparse[4096], sparse[67999], sparse[68000]);
sparse.fill(8);
console.log(sparse[4096], sparse[68000], sparse[69999]);

function fillArgument(): number {
    console.log("unexpected fill argument");
    return 8;
}
try {
    const invalid: number[] = new Array<number>(2.5).fill(fillArgument());
    console.log(invalid.length);
} catch {
    console.log("invalid length");
}

function readMixedIndices(): void {
    const path: (number | string)[] = [4, "item"];
    const saved = path[0];
    path[0] = "replacement";
    if (typeof saved === "number") console.log("saved", saved + 1);

    path[-1] = "negative";
    path[1.5] = 9;
    path[4] = "sparse";
    const fraction = path[1.5];
    if (typeof fraction === "number") console.log("fraction", fraction);
    const hole = path[3];
    console.log("named key", path[-1] === "negative", "hole", hole === undefined, "length", path.length);
    console.log("missing index", path[8] === undefined, path[8] !== null);

    // @ts-expect-error An undefined key becomes the property named "undefined".
    path[undefined] = "named";
    // @ts-expect-error The ignored result of console.log is an undefined key.
    const named = path[void console.log("key evaluated")];
    if (typeof named === "string") console.log("undefined key", named);
}

readMixedIndices();

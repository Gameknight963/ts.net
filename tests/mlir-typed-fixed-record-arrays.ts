export {};

function effect(code: number, value: number): number {
    console.log(code, value);
    return value;
}

function length(): number { return records.length; }
function masked(index: number): number { return records[effect(9, index) & 3].value; }

try { length(); } catch { console.log("length before initialization"); }
try { masked(0); } catch { console.log("index before initialization"); }

const records: { value: number }[] = [
    { value: effect(1, 8) }, { value: effect(2, 8) }, { value: 9 }, { value: 10 },
];

function read(index: number): number {
    const result = records[index];
    return result === undefined ? -1 : result.value;
}

function computedMask(index: number, mask: number): number {
    const result = records[index & mask];
    return result === undefined ? -1 : result.value;
}

console.log(length(), masked(9), masked(-1), masked(0.5), masked(0 / 0));
console.log(read(-0), read(-1), read(0.5), read(4), read(1 / 0), read(4294967296));
console.log(computedMask(9, 3), computedMask(9, 15), computedMask(-1, -1));
console.log(records[0] === records[0], records[0] === records[1]);

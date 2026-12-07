export {};

const shared = new Uint32Array(3);
const alias = shared;

function mark(value: number): number {
    console.log("write RHS", value);
    return value;
}

function run(): number {
    const data = alias;
    data[0] = -1;
    data[1] = 4294967298;
    data[2] = 3.75;
    console.log(data.length, data[0], data[1], data[2]);
    console.log(data[-1], data[0.5], data[4], data[NaN], data[Infinity]);
    data[-1] = mark(13);
    data[0.5] = mark(14);
    data[4] = mark(15);
    console.log(data[-1], data[0.5], data[4]);
    console.log((data[-0] = -2), shared[0]);
    data[1] += 4294967297;
    console.log(shared[1]);
    data[2]++;
    console.log(shared[2]);
    const empty = new Uint32Array();
    return empty.length;
}

console.log(run());
console.log(alias[0], alias[1], alias[2]);

function writeIntegerKeys(key: number): number {
    alias[key | 0] = mark(-5);
    console.log(alias[0], alias[1]);
    alias[key >>> 0] = mark(4294967299);
    console.log(alias[0], alias[1]);
    return alias.length;
}

writeIntegerKeys(-1);
writeIntegerKeys(1);

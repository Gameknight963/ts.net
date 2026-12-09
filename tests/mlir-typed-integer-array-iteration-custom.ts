export {};

function read(): number {
    const values = new Uint8Array(2);
    values[0] = 1;
    values[Symbol.iterator] = function* (): Generator<number, undefined, unknown> {
        yield 99;
        return undefined;
    };
    for (const value of values) return value;
    return -1;
}

console.log(read());

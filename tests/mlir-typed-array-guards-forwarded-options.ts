export {};

interface Row { value: number }

function read(row: Row | Row[]): number {
    if (Array.isArray(row)) return -2;
    return row.value;
}

function forward(row: Row, options: { skip?: boolean } = {}): number {
    if (options.skip) return -3;
    return read(row);
}

console.log(forward({ value: 10 }), forward({ value: 20 }, {}));

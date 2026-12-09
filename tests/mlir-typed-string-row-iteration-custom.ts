export {};

function run(): string {
    const rows: string[][] = [];
    rows.push(["ordinary"]);
    const iterator = Array.prototype[Symbol.iterator];
    try {
        Array.prototype[Symbol.iterator] = function* (): Generator<string[], undefined, unknown> {
            yield ["custom"];
            return undefined;
        };
        for (const row of rows) return row[0];
        return "empty";
    } finally {
        Array.prototype[Symbol.iterator] = iterator;
    }
}

console.log(run());

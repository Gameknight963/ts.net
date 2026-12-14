export {};

function capture(): string {
    const match = /(a)/.exec("a")!;
    const iterator = Array.prototype[Symbol.iterator];
    try {
        Array.prototype[Symbol.iterator] = function* (): Generator<string, undefined, unknown> {
            yield "custom";
            return undefined;
        };
        const [whole] = match;
        return whole;
    } finally {
        Array.prototype[Symbol.iterator] = iterator;
    }
}

console.log(capture());

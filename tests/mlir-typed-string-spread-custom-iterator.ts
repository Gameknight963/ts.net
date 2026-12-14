export {};

function spread(text: string): string {
    return [...text].join("|");
}

const original = String.prototype[Symbol.iterator];
let result = "";
try {
    Object.defineProperty(String.prototype, Symbol.iterator, {
        value: function* (): Generator<string, undefined, unknown> {
            yield "custom";
            yield "iterator";
            return undefined;
        },
    });
    result = spread("abc");
} finally {
    Object.defineProperty(String.prototype, Symbol.iterator, { value: original });
}
console.log(result);

export {};

interface Options {
    fuzzFactor?: number;
    compare?: (actual: string, expected: string) => boolean;
}

function count(text: string, options: Options = {}): number {
    const compare = options.compare || ((actual: string, expected: string): boolean => actual === expected);
    return (compare(text, "target") ? 1 : 0) + (options.fuzzFactor || 0);
}

Object.defineProperty(Object.prototype, "compare", {
    value: (actual: string, expected: string): boolean => actual !== expected,
    configurable: true
});
try {
    console.log(count("target", { fuzzFactor: 7 }));
    console.log(count("other", { fuzzFactor: 7 }));
} finally {
    delete (Object.prototype as Options).compare;
}

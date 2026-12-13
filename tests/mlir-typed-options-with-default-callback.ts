export {};

interface Options {
    fuzzFactor?: number;
    compare?: (actual: string, expected: string) => boolean;
}

function count(text: string, options: Options = {}): number {
    const words = text.split(",");
    const compare = options.compare || ((actual: string, expected: string): boolean => actual === expected);
    function visit(index: number): number {
        if (index >= words.length) return 0;
        return (compare(words[index], "target") ? 1 : 0) + visit(index + 1);
    }
    return (options.fuzzFactor || 0) + visit(0);
}

function forward(text: string, options: Options = {}): number {
    return count(text, options);
}

function suppliedNumber(value: number): number {
    console.log("evaluate option", value);
    return value;
}

console.log(forward("target,other,target"));
console.log(forward("target,other", { fuzzFactor: suppliedNumber(7) }));
console.log(forward("target", { fuzzFactor: NaN }));
console.log(forward("other", { fuzzFactor: 0 }));
console.log(count("target", { fuzzFactor: -2 }));

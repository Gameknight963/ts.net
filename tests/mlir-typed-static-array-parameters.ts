export {};

const words: string[] = ["a", "b", "c"];
const numbers: number[] = [2, 3, 5];
const bytes = new Uint8Array(4);
bytes[2] = 7;

function argument(): string[] {
    console.log("evaluate argument");
    return words;
}

try {
    // @ts-expect-error Exercise the runtime check before class initialization.
    Counter.count(argument());
} catch {
    console.log("class not initialized");
}

class Counter {
    static count(values: string[]): number { return values.length; }
    static sum(values: number[]): number { return values[0] + values[1]; }
    static read(values: Uint8Array): number { return values[2]; }
}

try {
    // @ts-expect-error Exercise the runtime check before alias initialization.
    count(argument());
} catch {
    console.log("alias not initialized");
}

const count = Counter.count;
const alsoCount = Counter.count;
const read = Counter.read;
console.log(Counter.count(argument()), count(["x"]), alsoCount(["a", "b"]));
console.log(Counter.sum(numbers), Counter.read(bytes), read(bytes));

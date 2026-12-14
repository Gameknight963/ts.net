export {};

class Counter {
    static count(values: string[]): number { return values.length; }
}

const count = Counter.count;
Counter.count = (values: string[]): number => values.length + 10;
const values: string[] = ["x", "y"];
console.log(Counter.count(values), count(values));

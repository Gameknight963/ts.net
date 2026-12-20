class Queue<T> {
    private values: T[];
    private size: number;

    constructor() {
        this.values = [];
        this.size = 0;
    }

    add(value: T): void {
        this.values[this.size] = value;
        this.size += 1;
    }

    first(): T | undefined { return this.values[0]; }
    count(): number { return this.size; }
}

const numbers = new Queue<number>();
const other = new Queue<number>();
numbers.add(7);
numbers.add(9);
other.add(3);
console.log(numbers.first(), numbers.count(), other.first(), other.count());

class Words {
    private values: string[];
    constructor() { this.values = []; }
    add(value: string): void { this.values.push(value); }
    first(): string | undefined { return this.values[0]; }
}
const words = new Words();
words.add("hello");
console.log(words.first());

class NumberQueue<T> {
    private items: T[];
    private size: number;
    constructor() {
        this.items = [];
        this.size = 0;
    }
    add(value: T): void {
        this.items[this.size] = value;
        this.size += 1;
    }
    poll(): T | undefined {
        if (this.size === 0) return undefined;
        var answer = this.items[0];
        if (this.size > 1) this.items[0] = this.items[--this.size];
        else this.size -= 1;
        return answer;
    }
}

const numbers = new NumberQueue<number>();
console.log(numbers.poll());
numbers.add(5);
numbers.add(10);
numbers.add(20);
console.log(numbers.poll(), numbers.poll(), numbers.poll(), numbers.poll());

class WordQueue<T> {
    private items: T[] = [];
    add(value: T): void { this.items.push(value); }
    poll(): T | undefined {
        if (this.items.length === 0) return undefined;
        let answer = this.items[0];
        this.items.pop();
        return answer;
    }
}
const words = new WordQueue<string>();
console.log(words.poll());
words.add("first");
words.add("second");
console.log(words.poll(), words.poll());

class NumberQueue<T> {
    private items: T[] = [];
    private size: number = 0;

    peek(): T | undefined {
        if (this.size === 0) return undefined;
        return this.items[0];
    }

    add(value: T): void {
        this.items[0] = value;
        this.size = 1;
    }

    addAfterHole(value: T): void {
        this.items[1] = value;
        this.size = 1;
    }
}

const empty = new NumberQueue<number>();
console.log(empty.peek());
empty.add(8);
console.log(empty.peek());
const hole = new NumberQueue<number>();
hole.addAfterHole(9);
console.log(hole.peek());

class WordQueue {
    private items: string[] = [];
    private size: number = 0;
    peek(): string | undefined {
        if (this.size === 0) return undefined;
        return this.items[0];
    }
    add(value: string): void {
        this.items[0] = value;
        this.size = 1;
    }
}
const words = new WordQueue();
console.log(words.peek());
words.add("hi");
console.log(words.peek());

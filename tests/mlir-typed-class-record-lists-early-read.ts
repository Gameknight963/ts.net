export {};

type Entry = { index: number };

class Queue {
    private entries: Entry[];

    constructor(early: boolean) {
        if (early) this.length();
        this.entries = [];
    }

    length(): number {
        return this.entries.length;
    }

    add(index: number): void {
        this.entries.push({ index });
    }
}

const queue = new Queue(false);
queue.add(1);
console.log(queue.length());
const premature = new Queue(true);
console.log(premature.length());

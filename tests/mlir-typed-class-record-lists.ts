export {};

type Entry = { text: string; index: number };

class Queue {
    private entries: Entry[];

    constructor() {
        this.entries = [];
    }

    add(text: string): void {
        this.entries.push({ text, index: 7 });
    }

    length(): number {
        return this.entries.length;
    }

    describe(index: number): string {
        const entry = this.entries[index];
        return entry.text + ":" + entry.index;
    }

    last(): string {
        const entry = this.entries.at(-1);
        return entry ? entry.text : "empty";
    }

    renameLast(text: string): void {
        this.entries.at(-1)!.text = text;
        this.entries.at(-1)!.index++;
    }

    pop(): void {
        this.entries.pop();
    }

    clear(): void {
        this.entries = [];
    }
}

const first = new Queue();
const second = new Queue();
first.add("one");
second.add("other");
first.add("two");
console.log(first.length(), second.length());
console.log(first.describe(0), first.describe(1), second.describe(0));
second.renameLast("renamed");
console.log(first.describe(0), second.describe(0));
first.pop();
console.log(first.last(), second.last());
first.clear();
console.log(first.length(), first.last(), second.length(), second.last());
first.add("fresh");
console.log(first.describe(0), second.describe(0));

export {};

type Item = { text: string; position: number };

class Queue {
    private items: Item[] = [];

    constructor() { this.add("constructor"); }

    add(text: string): void {
        this.items.push({ text, position: this.items.length });
    }

    snapshot(): Item[] {
        return this.items;
    }

    clear(): void {
        this.items = [];
    }
}

const first = new Queue();
const second = new Queue();
first.add("first");
second.add("second");
const previous = first.snapshot();
first.clear();
first.add("fresh");
console.log(first.snapshot()[0].text, second.snapshot()[1].text, previous[1].text, previous[1].position);

export {};

type Entry = { text: string };

class Builder {
    private items: Entry[];

    constructor() {
        this.items = [];
    }

    add(items: Entry[]): number {
        items.push({ text: "added" });
        return items.length;
    }

    addOwn(): number {
        this.items.push({ text: "seed" });
        return this.add(this.items);
    }
}

const builder = new Builder();
const other: Entry[] = [{ text: "existing" }];
console.log(builder.addOwn(), builder.add(other), other.length, builder.addOwn());

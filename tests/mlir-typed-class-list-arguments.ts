export {};

type Entry = { text: string };

class Builder {
    private items: Entry[];

    constructor() {
        this.items = [];
    }

    add(items: Entry[] = [], extra: number = 0): number {
        items.push({ text: "added" });
        return items.length + extra;
    }

    addOwn(): number {
        this.items.push({ text: "seed" });
        return this.add(this.items);
    }

    addThenReset(): number {
        return this.add(this.items, this.reset());
    }

    length(): number {
        return this.items.length;
    }

    reset(): number {
        console.log("reset");
        this.items = [];
        return 0;
    }
}

function sideEffect(): void {
    console.log("undefined evaluated");
}

const first = new Builder();
const second = new Builder();
console.log(first.add(), first.addOwn(), first.addOwn(), second.addOwn());
console.log(first.addThenReset(), first.length(), second.length());
console.log(first.add(void sideEffect()), first.add(), first.length());

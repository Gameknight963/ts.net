export {};

type Entry = { text: string };

function replacement(): string {
    console.log("replacement evaluated");
    return "new";
}

class Queue {
    private entries: Entry[];

    constructor() {
        this.entries = [];
    }

    add(text: string): void {
        this.entries.push({ text });
    }

    reset(): void {
        this.entries = [];
    }

    renameLast(): void {
        this.entries.at(-1)!.text = replacement();
    }
}

const queue = new Queue();
queue.add("original");
queue.reset();
queue.renameLast();

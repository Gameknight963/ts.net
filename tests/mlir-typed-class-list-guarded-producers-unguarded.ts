export {};

type Token = { text: string };

function textToken(text: string): Token | undefined {
    if (text === "") return undefined;
    return { text };
}

class Queue {
    private tokens: (Token | undefined)[];

    constructor() {
        this.tokens = [];
    }

    add(text: string): void {
        const value = textToken(text);
        this.tokens.push(value);
    }

    describe(): void {
        console.log(this.tokens.length, this.tokens[0]?.text ?? "missing", this.tokens[1]?.text ?? "missing");
    }
}

const queue = new Queue();
queue.add("");
queue.add("one");
queue.describe();

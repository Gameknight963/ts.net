export {};

type Token = { type: "text"; text: string } | { type: "br" };

function textToken(text: string): Token | undefined {
    if (text === "") return undefined;
    return { type: "text", text };
}

function breakToken(): Token {
    return { type: "br" };
}

class Queue {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    add(text: string): void {
        const value = textToken(text);
        if (value) this.tokens.push(value);
        this.tokens.push(breakToken());
    }

    length(): number {
        return this.tokens.length;
    }

    textAt(index: number): string {
        const token = this.tokens[index];
        return token.type === "text" ? token.text : "|";
    }
}

const queue = new Queue();
queue.add("");
queue.add("one");
queue.add("");
console.log(queue.length(), queue.textAt(0), queue.textAt(1), queue.textAt(3));

export {};

type Token = { type: "text"; text: string } | { type: "br" };

function textToken(text: string): Token | undefined {
    if (text !== "") return { type: "text", text };
}

function breakToken(enabled: boolean): Token | undefined {
    if (!enabled) return;
    return { type: "br" };
}

class Queue {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    add(text: string, addBreak: boolean): void {
        const value = textToken(text);
        if (value) this.tokens.push(value);
        const separator = breakToken(addBreak);
        if (separator) this.tokens.push(separator);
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
queue.add("", true);
queue.add("one", false);
queue.add("", false);
queue.add("", true);
console.log(queue.length(), queue.textAt(0), queue.textAt(1), queue.textAt(2));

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

type Entry = { text: string };

class Tokenizer {
    private readonly prefix: string = "!";

    scan(text: string): Entry | undefined {
        if (text === "") return;
        return { text: this.prefix + text };
    }
}

class Lexer {
    private tokenizer: Tokenizer = new Tokenizer();
    private entries: Entry[];

    constructor() {
        this.entries = [];
    }

    scanLocal(text: string): Entry | undefined {
        if (text !== "") return { text };
    }

    add(text: string, local: string): number {
        const token = this.tokenizer.scan(text);
        if (token) this.entries.push(token);
        const extra = this.scanLocal(local);
        if (extra) this.entries.push(extra);
        return this.entries.length;
    }

    textAt(index: number): string {
        return this.entries[index].text;
    }
}

const first = new Lexer();
const second = new Lexer();
console.log(first.add("", ""), first.add("word", "tail"), first.add("again", ""), second.add("other", ""));
console.log(first.textAt(0), first.textAt(1), first.textAt(2), second.textAt(0));

class LinkedTokenizer {
    lexer!: LinkedLexer;

    scan(text: string): Entry | undefined {
        if (text !== "") return { text: this.lexer.prefix + text };
    }
}

class LinkedLexer {
    readonly tokenizer: LinkedTokenizer;
    readonly prefix: string;
    private entries: Entry[];

    constructor(prefix: string) {
        this.prefix = prefix;
        this.entries = [];
        this.tokenizer = new LinkedTokenizer();
        this.tokenizer.lexer = this;
    }

    add(text: string): number {
        const value = this.tokenizer.scan(text);
        if (value) this.entries.push(value);
        return this.entries.length;
    }

    textAt(index: number): string {
        return this.entries[index].text;
    }
}

const linkedFirst = new LinkedLexer("a:");
const linkedSecond = new LinkedLexer("b:");
console.log(linkedFirst.add(""), linkedFirst.add("word"), linkedSecond.add("other"));
console.log(linkedFirst.textAt(0), linkedSecond.textAt(0));

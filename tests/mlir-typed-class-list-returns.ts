export {};

type Token = { text: string };

class Lexer {
    private tokens: Token[];
    private reads: number = 0;

    constructor() {
        this.tokens = [];
    }

    static lex(text: string): Token[] {
        const lexer = new Lexer();
        lexer.add(text);
        return lexer.result(true);
    }

    add(text: string): void {
        this.tokens.push({ text });
    }

    result(firstBranch: boolean): Token[] {
        this.reads++;
        if (firstBranch) return this.tokens;
        return this.tokens;
    }

    readCount(): number {
        return this.reads;
    }

    reset(): void {
        this.tokens = [];
    }
}

function appendPlain(tokens: Token[], text: string): void {
    tokens.push({ text });
}

class Parser {
    static parse(tokens: Token[]): string {
        return tokens[0].text;
    }
}

const first = new Lexer();
const second = new Lexer();
first.add("first");
second.add("second");
const before = first.result(true);
first.reset();
first.add("reset");
appendPlain(before, "old only");
appendPlain(second.result(false), "second only");
const current = first.result(false);
const other = second.result(true);
console.log(before.length, before[1].text, current.length, current[0].text);
console.log(other.length, other[1].text, first.readCount(), second.readCount());
console.log(Parser.parse(current), Parser.parse(other), Parser.parse(Lexer.lex("static")));

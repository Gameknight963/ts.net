export {};

type Token = { raw: string; type: string };

function createToken(raw: string): Token | undefined {
    if (raw.length === 0) return undefined;
    const row: Token = { raw, type: "text" };
    return row;
}

function forwardToken(raw: string): Token | undefined {
    return createToken(raw);
}

class Lexer {
    private tokens: Token[];

    constructor() { this.tokens = []; }

    push(raw: string): void { this.tokens.push(forwardToken(raw)!); }
    count(): number { return this.tokens.length; }
    last(): string { return this.tokens.at(-1)?.raw ?? "empty"; }
}

const lexer = new Lexer();
lexer.push("first");
console.log(lexer.count(), lexer.last());
lexer.push("");
console.log(lexer.count(), lexer.last());

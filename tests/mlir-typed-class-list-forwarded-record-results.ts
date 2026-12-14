export {};

type Token = { raw: string; type: string };
type State = { live: boolean; last?: Token };

function createToken(raw: string): Token {
    const row: Token = { raw, type: "text" };
    return row;
}

function forwardToken(raw: string): Token {
    return createToken(raw);
}

class Lexer {
    private tokens: Token[];
    private state: State;

    constructor() {
        this.tokens = [];
        this.state = { live: true };
    }

    push(raw: string, direct: boolean): void {
        if (direct) this.tokens.push(createToken(raw));
        else this.tokens.push(forwardToken(raw));
        this.state.last = this.tokens.at(-1);
    }

    rename(): void {
        const row = this.state.last;
        if (row) row.raw = "renamed";
    }

    last(): string { return this.state.last?.raw ?? "empty"; }
    lastInList(): string { return this.tokens.at(-1)?.raw ?? "empty"; }
}

const lexer = new Lexer();
console.log(lexer.last());
lexer.push("first", true);
console.log(lexer.last());
lexer.push("second", false);
console.log(lexer.last());
lexer.rename();
console.log(lexer.last(), lexer.lastInList());

export {};

type Token = { type: string; raw: string };
type State = { top: boolean; lastToken?: Token };

class Tokenizer {
    lexer!: Lexer;

    renamePrevious(): void {
        const previous = this.lexer.state.lastToken;
        if (previous) previous.raw = "renamed";
    }
}

class Lexer {
    readonly state: State;
    private tokenizer = new Tokenizer();
    private tokens: Token[];

    constructor() {
        this.state = { top: true };
        this.tokens = [];
        this.tokenizer.lexer = this;
    }

    push(type: string, raw: string): void { this.tokens.push({ type, raw }); }
    sample(tokens: Token[] = []): void {
        const outer = this.state.lastToken;
        this.state.lastToken = tokens.at(-1);
        this.tokenizer.renamePrevious();
        console.log(this.state.lastToken?.type ?? "empty");
        this.state.lastToken = outer;
    }
    sampleOwned(): void { this.sample(this.tokens); }
    previousKind(): string { return this.state.lastToken?.type ?? "empty"; }
    lastRaw(): string { return this.tokens.at(-1)?.raw ?? "empty"; }
}

const lexer = new Lexer();
lexer.sample();
lexer.push("heading", "# heading");
lexer.sampleOwned();
lexer.sample([{ type: "child", raw: "nested" }]);
{
    const tokens: Token[] = [{ type: "first", raw: "untouched" }];
    tokens.push({ type: "local", raw: "before" });
    lexer.sample(tokens);
    console.log(tokens.at(0)?.raw ?? "empty", tokens.at(-1)?.raw ?? "empty");
}
lexer.sample([]);
console.log(lexer.previousKind(), lexer.lastRaw());

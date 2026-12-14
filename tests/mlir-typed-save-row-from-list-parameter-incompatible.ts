export {};

type Token = { type: string; raw: string };
type State = { top: boolean; lastToken?: Token };

class Lexer {
    private state: State;
    private tokens: Token[];

    constructor() {
        this.state = { top: true };
        this.tokens = [];
    }

    push(type: string, raw: string): void { this.tokens.push({ type, raw }); }
    sample(tokens: Token[]): void {
        this.state.lastToken = tokens.at(-1);
        console.log(this.state.lastToken?.raw ?? "empty");
    }
    sampleOwned(): void { this.sample(this.tokens); }
}

const lexer = new Lexer();
lexer.push("heading", "# heading");
lexer.sampleOwned();
{
    const tokens = [{ type: "child", raw: "nested", extra: 42 }];
    lexer.sample(tokens);
    console.log(tokens.at(-1)?.extra);
}

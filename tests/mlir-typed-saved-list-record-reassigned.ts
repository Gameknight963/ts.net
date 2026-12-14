export {};

type Token = { raw: string };
type State = { active: boolean; last?: Token };

class Lexer {
    private state: State;
    private tokens: Token[];

    constructor() {
        this.state = { active: true };
        this.tokens = [];
    }

    add(raw: string, replace: boolean): void {
        this.tokens.push({ raw });
        this.save(this.tokens, replace);
    }

    private save(tokens: Token[], replace: boolean): void {
        if (replace) tokens = [{ raw: "replacement" }];
        this.state.last = tokens.at(-1);
    }

    last(): string { return this.state.last?.raw ?? "empty"; }
}

const lexer = new Lexer();
lexer.add("original", false);
console.log(lexer.last());
lexer.add("original", true);
console.log(lexer.last());

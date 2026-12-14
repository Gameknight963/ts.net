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

    add(raw: string): void {
        this.append(this.tokens, raw);
    }

    private append(tokens: Token[], raw: string): void {
        tokens.push({ raw });
        this.save(this.tokens);
    }

    custom(): void {
        const local: Token[] = [];
        Object.defineProperty(local, "at", {
            value: (): Token => ({ raw: "overridden" }),
        });
        this.save(local);
    }

    private save(tokens: Token[]): void {
        this.state.last = tokens.at(-1);
    }

    last(): string { return this.state.last?.raw ?? "empty"; }
}

const lexer = new Lexer();
lexer.add("original");
console.log(lexer.last());
lexer.custom();
console.log(lexer.last());

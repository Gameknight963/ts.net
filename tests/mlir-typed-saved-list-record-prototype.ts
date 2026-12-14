export {};

type Token = { raw: string };
type State = { top: boolean; lastToken?: Token };

class Lexer {
    private state: State;
    private tokens: Token[];

    constructor() {
        this.state = { top: true };
        this.tokens = [];
    }

    read(): string { return this.state.lastToken?.raw ?? "empty"; }

    push(raw: string): void {
        this.tokens.push({ raw });
        this.state.lastToken = this.tokens.at(-1);
    }
}

Object.defineProperty(Object.prototype, "lastToken", {
    value: { raw: "inherited" },
    configurable: true,
    writable: true,
});

try {
    const lexer = new Lexer();
    console.log(lexer.read());
    lexer.push("own");
    console.log(lexer.read());
} finally {
    Reflect.deleteProperty(Object.prototype, "lastToken");
}

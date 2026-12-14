export {};

type Token = { label: string };
type State = { live: boolean; last?: Token };

function readToken(label: string): Token | undefined {
    console.log("produce", label);
    if (label.length === 0) return;
    return { label };
}

class Lexer {
    private tokens: Token[];
    private state: State;

    constructor() {
        this.tokens = [];
        this.state = { live: true };
    }

    read(first: string, second: string): string {
        this.append(this.tokens, first, second);
        return this.state.last?.label ?? "empty";
    }

    private append(tokens: Token[], first: string, second: string): void {
        let token: Token | undefined;
        if (token = readToken(first)) tokens.push(token);
        if (first.length > 0 && first !== "skip" && (token = readToken(second))) tokens.push(token);
        else console.log("remaining", token?.label ?? "cleared");
        this.state.last = tokens.at(-1);
    }
}

const lexer = new Lexer();
console.log(lexer.read("", ""), lexer.read("skip", "not called"),
    lexer.read("heading", ""), lexer.read("heading", "text"));

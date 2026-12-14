export {};

type Token = { label: string };
type State = { live: boolean; last?: Token };

function readToken(label: string): Token | undefined {
    console.log("produce", label);
    if (label.length === 0) return;
    return { label };
}

class Lexer {
    private tokens: (Token | undefined)[];
    private state: State;

    constructor() {
        this.tokens = [];
        this.state = { live: true };
    }

    read(label: string): string {
        this.append(this.tokens, label);
        return this.state.last?.label ?? "empty";
    }

    private append(tokens: (Token | undefined)[], label: string): void {
        let token: Token | undefined;
        if (token = readToken(label)) {
            if (label.length > 0 && (token = readToken(""))) tokens.push(token);
            else tokens.push(token);
        }
        console.log("length", tokens.length);
        this.state.last = tokens.at(-1);
    }
}

const lexer = new Lexer();
console.log(lexer.read(""), lexer.read("heading"), lexer.read(""));

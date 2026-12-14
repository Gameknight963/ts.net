export {};

type Token = { label: string; group?: string };
type State = { live: boolean; last?: Token };
type Extension = (this: { lexer: Lexer }, label: string, tokens: Token[]) => Token | undefined;
type Options = { extensions?: { block?: Extension[] } | null };
const defaults: Options = { extensions: null };

function readToken(label: string): Token | undefined {
    console.log("produce", label);
    const capture = /^(.+?)(?:!([a-z]*))?$/.exec(label);
    if (capture && capture[0].length > 0) return { label: capture[0], group: capture[2] };
}

class Lexer {
    private tokens: Token[];
    private state: State;
    private options: Options;

    constructor(options?: Options) {
        this.options = options || defaults;
        this.tokens = [];
        this.state = { live: true };
    }

    read(first: string, second: string): string {
        this.append(this.tokens, first, second);
        return (this.state.last?.label ?? "empty") + ":" + (this.state.last?.group ?? "missing");
    }

    private append(tokens: Token[], first: string, second: string): void {
        let token: Token | undefined;
        if (this.options.extensions?.block?.some((extension: Extension): boolean => {
            console.log("extension invoked");
            if (token = extension.call({ lexer: this }, first, tokens)) {
                tokens.push(token);
                return true;
            }
            return false;
        })) return;
        if (token = readToken(first)) tokens.push(token);
        if (first.length > 0 && first !== "skip" && (token = readToken(second))) tokens.push(token);
        else console.log("remaining", token?.label ?? "cleared");
        this.state.last = tokens.at(-1);
    }
}

const lexer = new Lexer();
console.log(lexer.read("", ""), lexer.read("skip", "not called"),
    lexer.read("heading", ""), lexer.read("heading", "text!"), lexer.read("heading", "text!tag"));
console.log(new Lexer({}).read("omitted", ""), new Lexer({ extensions: null }).read("null", ""));

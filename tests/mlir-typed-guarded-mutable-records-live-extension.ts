export {};

type Token = { label: string };
type Extension = (this: { lexer: Lexer }, label: string) => Token | undefined;
type Options = { extensions?: { block?: Extension[] } | null };
const defaults: Options = { extensions: null };

class Lexer {
    private tokens: Token[];
    private options: Options;

    constructor(options?: Options) {
        this.tokens = [];
        this.options = options || defaults;
    }

    read(label: string): string {
        this.append(this.tokens, label);
        return this.tokens.at(-1)?.label ?? "empty";
    }

    private append(tokens: Token[], label: string): void {
        let token: Token | undefined;
        if (this.options.extensions?.block?.some((extension: Extension): boolean => {
            if (token = extension.call({ lexer: this }, label)) {
                tokens.push(token);
                return true;
            }
            return false;
        })) return;
        if (token = { label }) tokens.push(token);
    }

    decorate(label: string): string { return "[" + label + "]"; }
}

const lexer = new Lexer({ extensions: { block: [function (this: { lexer: Lexer }, label: string): Token {
    console.log("extension invoked", label);
    return { label: this.lexer.decorate(label) };
}] } });
console.log(lexer.read("heading"));

export {};
type Token = { type: "text"; raw: string; text: string };
type Heading = { type: "heading"; raw: string; text: string; depth: number; tokens: Token[] };

type State = { live: boolean; last?: Heading };
type Extension = (this: { lexer: Lexer }, text: string, tokens: Token[]) => Token | undefined;
type Options = { extensions?: { inline?: Extension[] } | null };
const defaults: Options = { extensions: null };
class Lexer {
    private options: Options;
    private tokens: Heading[];
    private state: State;
    private queue: { text: string; tokens: Token[] }[];

    constructor(options?: Options) {
        this.options = options || defaults;
        this.tokens = [];
        this.state = { live: true };
        this.queue = [];
    }

    private inline(text: string, tokens: Token[] = []): Token[] {
        this.queue.push({ text, tokens });
        return tokens;
    }

    private fill(text: string, tokens: Token[]): void { this.#fillInner(text, tokens); }

    #fillInner(text: string, tokens: Token[]): void {
        if (this.options.extensions?.inline?.some((extension: Extension): boolean => {
            const item = extension.call({ lexer: this }, text, tokens);
            if (!item) return false;
            tokens.push(item);
            return true;
        })) return;
        tokens.push({ type: "text", raw: text, text });
    }

    private drain(): void {
        for (let i: number = 0; i < this.queue.length; i++) {
            const entry = this.queue[i];
            if (i === 0) {
                this.fill(entry.text + " first", entry.tokens);
            } else {
                this.fill(entry.text, entry.tokens);
            }
        }
    }

    private heading(text: string): Heading {
        return { type: "heading", raw: text, text, depth: 1, tokens: this.inline(text) };
    }

    countAndAppend(): string {
        const first = this.tokens.at(0);
        const last = this.tokens.at(-1);
        if (!first || !last) return "empty";
        first.tokens.push({ type: "text", raw: "extra", text: "extra" });
        return first.tokens.length + ":" + last.tokens.length;
    }

    lex(text: string): string {
        this.tokens.push(this.heading(text));
        this.drain();
        this.state.last = this.tokens.at(-1);
        const heading = this.tokens.at(-1);
        if (heading?.type === "heading") return heading.tokens[0].raw;
        return this.state.last?.raw ?? "empty";
    }
}
const lexer = new Lexer();
console.log(lexer.lex("# first"), lexer.lex("# second"));
console.log(lexer.countAndAppend());

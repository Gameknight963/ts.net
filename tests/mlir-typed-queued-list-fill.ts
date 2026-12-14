export {};
type Leaf = { raw: string; size: number };
type Token = { type: "text"; raw: string; text: string; children?: Leaf[] };
type Heading = { type: "heading"; raw: string; text: string; depth: number; tokens: Token[] };

type State = { live: boolean; last?: Heading };
class Lexer {
    private tokens: Heading[];
    private state: State;
    private queue: { text: string; tokens: Token[] }[];

    constructor() {
        this.tokens = [];
        this.state = { live: true };
        this.queue = [];
    }

    private inline(text: string, tokens: Token[] = []): Token[] {
        this.queue.push({ text, tokens });
        return tokens;
    }

    private fill(text: string, tokens: Token[]): void {
        const first = this.makeText(text);
        tokens.push(first);
        let second: Token | undefined;
        if (second = this.tryMakeText(text)) {
            console.log(first === second, first.children!.length, first.children![0].size);
            tokens.push(second);
        }
    }

    private makeText(text: string): Token {
        return { type: "text", raw: text, text, children: this.scan(text) };
    }

    private scan(text: string): Leaf[] {
        const parts: Leaf[] = [];
        parts.push({ raw: text, size: text.length });
        return parts;
    }

    private tryMakeText(text: string): Token | undefined {
        if (text.includes("second")) return { type: "text", raw: text, text };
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

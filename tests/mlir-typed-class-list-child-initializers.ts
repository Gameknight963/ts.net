export {};

type TextToken = { type: "text"; raw: string; text: string };
type Heading = { type: "heading"; raw: string; text: string; depth: number; tokens: TextToken[] };
type State = { live: boolean; last?: Heading };

class Lexer {
    private headings: Heading[];
    private state: State;

    constructor() {
        this.headings = [];
        this.state = { live: true };
    }

    private inline(text: string): TextToken[] {
        const tokens: TextToken[] = [];
        tokens.push({ type: "text", raw: text, text });
        return tokens;
    }

    private heading(text: string): Heading {
        return { type: "heading", raw: text, text, depth: 1, tokens: this.inline(text) };
    }

    lex(text: string): string {
        this.headings.push(this.heading(text));
        this.state.last = this.headings.at(-1);
        const heading = this.headings.at(-1);
        if (heading?.type === "heading") return heading.tokens[0].raw;
        return this.state.last?.raw ?? "empty";
    }

    countAndAppend(): string {
        const first = this.headings.at(0);
        const last = this.headings.at(-1);
        if (!first || !last) return "empty";
        first.tokens.push({ type: "text", raw: "extra", text: "extra" });
        return first.tokens.length + ":" + last.tokens.length;
    }
}

const lexer = new Lexer();
console.log(lexer.lex("# first"), lexer.lex("# second"));
console.log(lexer.countAndAppend());

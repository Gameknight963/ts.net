export {};

type TextToken = { type: "text"; raw: string; text: string };
type Heading = { type: "heading"; raw: string; tokens: TextToken[] | undefined };

class Lexer {
    private headings: Heading[];

    constructor() { this.headings = []; }

    private inline(text: string): TextToken[] | undefined {
        if (text.length > 0) {
            const tokens: TextToken[] = [];
            tokens.push({ type: "text", raw: text, text });
            return tokens;
        }
    }

    private heading(text: string): Heading {
        return { type: "heading", raw: text, tokens: this.inline(text) };
    }

    lex(text: string): string {
        this.headings.push(this.heading(text));
        return this.headings.at(-1)?.tokens?.[0]?.raw ?? "missing";
    }
}

const lexer = new Lexer();
console.log(lexer.lex("# heading"), lexer.lex(""));

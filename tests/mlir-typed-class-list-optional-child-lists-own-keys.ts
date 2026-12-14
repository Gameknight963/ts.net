export {};

type TextToken = { type: "text"; raw: string };
type Heading = { type: "heading"; raw: string; tokens: TextToken[] };
type Token = TextToken | Heading;

class Lexer {
    private tokens: Token[];

    constructor() { this.tokens = []; }

    private inline(text: string): TextToken[] {
        const tokens: TextToken[] = [];
        if (text.length > 0) tokens.push({ type: "text", raw: text });
        return tokens;
    }

    private heading(text: string): Heading {
        return { type: "heading", raw: text, tokens: this.inline(text) };
    }

    lex(text: string, heading: boolean): boolean {
        if (heading) this.tokens.push(this.heading(text));
        else this.tokens.push({ type: "text", raw: text });
        const last = this.tokens.at(-1);
        return last !== undefined && "tokens" in last;
    }
}

const lexer = new Lexer();
console.log(lexer.lex("heading", true), lexer.lex("", true), lexer.lex("paragraph", false));

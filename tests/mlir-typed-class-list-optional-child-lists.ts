export {};

type TextToken = { type: "text"; raw: string; text: string; tokens?: undefined };
type Heading = { type: "heading"; raw: string; text: string; depth: number; tokens: TextToken[] };
interface GenericToken { [key: string]: any; type: string; raw: string; tokens?: TextToken[] }
type Token = TextToken | Heading | GenericToken;
type State = { live: boolean; last?: Token };

class Lexer {
    private tokens: Token[];
    private state: State;

    constructor() {
        this.tokens = [];
        this.state = { live: true };
    }

    private inline(text: string): TextToken[] {
        const tokens: TextToken[] = [];
        if (text !== "# empty") tokens.push({ type: "text", raw: text, text });
        return tokens;
    }

    private heading(text: string): Heading {
        return { type: "heading", raw: text, text, depth: 1, tokens: this.inline(text) };
    }

    readChildLength(): number {
        const last = this.tokens.at(-1);
        if (!last) return -2;
        try {
            return last.tokens!.length;
        } catch {
            return -1;
        }
    }

    lex(text: string): string {
        if (text.startsWith("#")) this.tokens.push(this.heading(text));
        else this.tokens.push({ type: "text", raw: text, text });
        this.state.last = this.tokens.at(-1);
        const heading = this.tokens.at(-1);
        if (heading && heading.tokens)
            return heading.tokens.length === 0 ? "empty child list" : heading.tokens[0].raw;
        return this.state.last?.raw ?? "empty";
    }
}

const lexer = new Lexer();
console.log(lexer.lex("# first"), lexer.readChildLength());
console.log(lexer.lex("# empty"), lexer.readChildLength());
console.log(lexer.lex("paragraph"), lexer.readChildLength());

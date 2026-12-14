export {};
type Token = { raw: string; title?: string | null; tokens?: Token[] };
type Job = { text: string; tokens: Token[] };
type Heading = { raw: string; tokens: Token[] };

class Lexer {
    private queue: Job[];
    private headings: Heading[];
    constructor() {
        this.queue = [];
        this.headings = [];
    }
    private enqueue(text: string, tokens: Token[] = []): Token[] {
        this.queue.push({ text, tokens });
        return tokens;
    }
    private scan(text: string, tokens: Token[] = []): Token[] {
        try {
            return this.scanInner(text, tokens);
        } finally {
            console.log("scan cleanup", text);
        }
    }
    private scanInner(text: string, tokens: Token[]): Token[] {
        if (text.length === 1) {
            tokens.push({ raw: text });
        } else if (text.length > 1) {
            tokens.push(this.link(text));
        }
        return tokens;
    }
    private link(text: string): Token {
        const label: string = text.length > 2 ? "" : text;
        const title = label || null;
        if (text.length === 2) return { raw: text, title, tokens: this.scan(text.slice(1)) };
        const tokens = this.scan(text.slice(1));
        tokens.push({ raw: "appended before storing" });
        console.log("store children", text, tokens.length);
        return { raw: text, title, tokens };
    }
    private drain(): void {
        for (let i = 0; i < this.queue.length; i++) {
            const job = this.queue[i];
            this.scan(job.text, job.tokens);
        }
    }
    compareChildren(): void {
        const first = this.headings[0].tokens[0];
        const second = this.headings[1].tokens[0];
        first.tokens!.push({ raw: "only first" });
        console.log(first.tokens!.length, second.tokens!.length);
    }
    parse(text: string): void {
        this.headings.push({ raw: text, tokens: this.enqueue(text) });
        this.drain();
        const root = this.headings.at(-1);
        if (!root) return;
        const token = root.tokens[0];
        const child = token.tokens![0];
        console.log(token.raw, token.title === null, child.title, child.tokens![0].title === undefined);
    }
}

const lexer = new Lexer();
lexer.parse("abc");
lexer.parse("xyz");
lexer.compareChildren();

export {};

type Token = { raw: string };
type Job = { src: string; tokens: Token[] };

class Parser {
    private jobs: Job[];

    constructor() { this.jobs = []; }

    private create(src: string): Token[] {
        const tokens: Token[] = [];
        tokens.push({ raw: src });
        return tokens;
    }

    private enqueue(src: string, tokens: Token[] = []): Token[] {
        this.jobs.push({ src, tokens });
        return tokens;
    }

    parse(src: string): number { return this.enqueue(src, this.create(src)).length; }
    parseNull(src: string): boolean {
        const saved = this.enqueue(src, null as unknown as Token[]);
        return saved === null && this.jobs.at(-1)!.tokens === null;
    }
}

const parser = new Parser();
console.log(parser.parse("heading"), parser.parseNull("null"));

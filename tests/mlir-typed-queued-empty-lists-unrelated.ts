export {};
type Token = { raw: string };
type Job = { src: string; tokens: Token[] };

class Parser {
    private queue: Job[];
    private unrelated: Job[];
    constructor() {
        this.queue = [];
        this.unrelated = [];
    }
    private enqueue(src: string, tokens: Token[] = []): Token[] {
        this.queue.push({ src, tokens });
        return tokens;
    }
    run(src: string): number {
        const tokens = this.enqueue(src);
        this.unrelated.push({ src, tokens: [{ raw: "initial" }] });
        const job = this.unrelated[0];
        job.tokens.push({ raw: job.src });
        return 100 * tokens.length + 10 * this.queue[0].tokens.length + job.tokens.length;
    }
}
const parser = new Parser();
console.log(parser.run("text"));

export {};

type Token = { raw: string };
type Job = { src: string; tokens: Token[] };

function observe(src: string): string {
    console.log("default argument", src);
    return src;
}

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

    private fill(): void {
        for (let i: number = 0; i < this.jobs.length; i++) {
            const job = this.jobs[i];
            job.tokens.push({ raw: job.src + "!" });
        }
    }

    parse(src: string): string { return this.finish(this.enqueue(src, this.create(src))); }
    parseEmpty(src: string): string { return this.finish(this.enqueue(src, [])); }
    parseOmitted(src: string): string { return this.finish(this.enqueue(src)); }
    parseUndefined(src: string): string { return this.finish(this.enqueue(src, void observe(src))); }

    private finish(saved: Token[]): string {
        const before = saved.length;
        this.fill();
        const job = this.jobs.at(-1);
        if (!job) return "missing";
        return before + ":" + saved.at(-1)!.raw + ":" + job.tokens.length;
    }
}

const parser = new Parser();
console.log(parser.parse("heading"), parser.parseEmpty("paragraph"));
console.log(parser.parseOmitted("first"), parser.parseOmitted("second"));
console.log(new Parser().parseUndefined("undefined"));

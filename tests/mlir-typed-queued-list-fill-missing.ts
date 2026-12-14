export {};
type Token = { raw: string };
type Job = { text: string; tokens?: Token[] };

class Lexer {
    private queue: Job[] = [];
    private other: Job[] = [];
    private fill(text: string, tokens: Token[] | undefined): void {
        console.log(text);
        tokens!.push({ raw: text });
    }
    run(): void {
        this.queue.push({ text: "queued", tokens: [] });
        this.other.push({ text: "other" });
        this.fill("before mutation", this.queue[0].tokens);
        console.log(this.queue[0].tokens![0].raw);
        try {
            this.fill("before failure", this.other[0].tokens);
        } catch {
            console.log("failed in fill");
        }
    }
}
new Lexer().run();

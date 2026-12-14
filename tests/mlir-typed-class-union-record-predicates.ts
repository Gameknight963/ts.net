export {};

type Token =
    | { type: "text"; raw: string }
    | { type: "br"; raw: string };

class Renderer {
    private tokens: Token[] = [];

    constructor() {
        this.tokens.push({ type: "br", raw: "|" });
        this.tokens.push({ type: "text", raw: "" });
        this.tokens.push({ type: "text", raw: "word" });
    }

    someRaw(): boolean { return this.tokens.some((token: Token): boolean => token.raw.length > 0); }
    everyRaw(): boolean { return this.tokens.every((token: Token): boolean => token.raw.length > 0); }
    everyNonNegative(): boolean { return this.tokens.every((token: Token): boolean => token.raw.length >= 0); }
}

const renderer = new Renderer();
console.log(renderer.someRaw(), renderer.everyRaw(), renderer.everyNonNegative());

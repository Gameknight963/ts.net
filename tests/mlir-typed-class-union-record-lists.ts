export {};

type Token =
    | { type: "text"; raw: string; text: string; escaped: boolean }
    | { type: "br"; raw: string; text?: undefined; escaped?: undefined };

class Renderer {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    render(): string {
        this.tokens.push({ type: "br", raw: "|" });
        this.tokens.push({ escaped: false, text: "", raw: "empty", type: "text" });
        this.tokens.push({ type: "text", raw: "abc", text: "abc", escaped: true });
        return this.join(this.tokens);
    }

    join(tokens: Token[] = []): string {
        tokens.push({ type: "br", raw: "!" });
        let result = "";
        for (const token of tokens) {
            result += (token.text ?? token.raw) + ((token.escaped ?? true) ? "T" : "F");
        }
        return result;
    }
}

const renderer = new Renderer();
console.log(renderer.join(), renderer.render(), renderer.render(), renderer.join());

export {};

type Token = { type: "text"; text: string } | { type: "br" };

class Renderer {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    render(): void {
        this.tokens.push({ type: "text", text: "" });
        this.tokens.push({ type: "br" });
        this.logKeys(this.tokens);
    }

    logKeys(tokens: Token[]): void {
        for (const token of tokens) {
            console.log(token.type, "text" in token, Object.keys({ ...token }).join(","));
        }
    }
}

new Renderer().render();

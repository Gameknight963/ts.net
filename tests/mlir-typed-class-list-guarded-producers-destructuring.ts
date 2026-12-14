export {};

type Text = { type: "text"; text: string };
type Token = Text | { type: "br" };

function textToken(text: string): Text | undefined {
    if (text === "") return undefined;
    return { type: "text", text };
}

function breakToken(): Token {
    return { type: "br" };
}

class TextRenderer {
    text({ text }: Text): string {
        return text;
    }
}

class Queue {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    render(text: string): string {
        this.tokens.push(breakToken());
        const token = textToken(text);
        if (token) this.tokens.push(token);
        return this.renderAll(this.tokens);
    }

    renderAll(tokens: Token[]): string {
        const renderer = new TextRenderer();
        let output = "";
        for (const token of tokens) {
            output += token.type === "text" ? renderer.text(token) : "|";
        }
        return output;
    }
}

const queue = new Queue();
console.log(queue.render(""), queue.render("one"), queue.render(""));

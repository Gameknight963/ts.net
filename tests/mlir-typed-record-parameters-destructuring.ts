export {};

type Token = { text: string; weight: number };

class TextRenderer {
    private prefix: string;
    private total = 0;
    constructor(prefix: string) { this.prefix = prefix; }
    render({ text: content, weight }: Token): string {
        this.total += weight;
        return this.prefix + content;
    }
    count(): number { return this.total; }
}

function describe({ text, weight: count }: Token, extra: number = count): string {
    return text + ":" + (count + extra);
}

const token: Token = { text: "word", weight: 3 };
const renderer = new TextRenderer("item:");
console.log(renderer.render(token), describe(token, 5));
console.log(renderer.render({ text: "other", weight: 8 }), renderer.count(), describe(token));

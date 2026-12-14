export {};

type Token = { type: "text"; raw: string; text: string } | { type: "br"; raw: string };
type Link = { href: string; title: string };
type Tokens = Token[] & { links: Record<string, Link> };

class Lexer {
    private tokens: Tokens;

    constructor() {
        this.tokens = [] as unknown as Tokens;
        this.tokens.links = Object.create(null);
    }

    add(label: string, href: string): string {
        this.tokens.push({ type: "text", raw: label, text: label });
        this.tokens.push({ type: "br", raw: "|" });
        if (!this.tokens.links[label]) this.tokens.links[label] = { href, title: "reference" };
        return this.render(this.tokens);
    }

    href(label: string): string {
        const link = this.tokens.links[label];
        return link ? link.href : "missing";
    }

    hasLink(label: string): boolean {
        return Object.hasOwn(this.tokens.links, label);
    }

    render(tokens: Token[]): string {
        let output = "";
        for (const token of tokens) {
            output += token.type === "text" ? token.text : token.raw;
        }
        return output;
    }
}

const first = new Lexer();
const second = new Lexer();
console.log(first.add("one", "/first"), first.add("one", "/ignored"), second.add("one", "/second"));
console.log(first.href("one"), second.href("one"), first.href("absent"));
console.log(first.hasLink("one"), second.hasLink("absent"));

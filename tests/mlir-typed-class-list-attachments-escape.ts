export {};

type Token = { text: string };
type Tokens = Token[] & { links: Record<string, { href: string }> };

class Lexer {
    private tokens: Tokens;

    constructor() {
        this.tokens = [] as unknown as Tokens;
        this.tokens.links = Object.create(null);
    }

    add(text: string, href: string): void {
        this.tokens.push({ text });
        this.tokens.links[text] = { href };
    }

    link(label: string): string {
        return this.tokens.links[label].href;
    }

    result(): Token[] {
        return this.tokens;
    }
}

const lexer = new Lexer();
lexer.add("reference", "/path");
const tokens = lexer.result();
console.log(tokens.length, tokens[0].text, lexer.link("reference"));
console.log(Object.hasOwn(tokens, "links"));

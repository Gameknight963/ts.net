export {};

type Token = { text: string };
type Link = { href: string; title: string };
type Tokens = Token[] & { links: Record<string, Link> };

class Lexer {
    private tokens: Tokens;

    constructor() {
        this.tokens = [] as unknown as Tokens;
        this.tokens.links = Object.create(null);
    }

    static lex(text: string, href: string): Tokens {
        const lexer = new Lexer();
        lexer.add(text, href);
        console.log(lexer.href(text));
        return lexer.result();
    }

    add(text: string, href: string): void {
        this.tokens.push({ text });
        if (!this.tokens.links[text]) this.tokens.links[text] = { href, title: "reference" };
    }

    href(label: string): string {
        const link = this.tokens.links[label];
        return link ? link.href : "missing";
    }

    hasLink(label: string): boolean {
        if (this.tokens.links && Object.hasOwn(this.tokens.links, label)) return true;
        return false;
    }

    result(): Tokens {
        return this.tokens;
    }
}

class Parser {
    static parse(tokens: Token[]): string {
        return tokens[0].text;
    }
}

const first = new Lexer();
const second = new Lexer();
first.add("__proto__", "/first");
first.add("__proto__", "/ignored");
second.add("__proto__", "/second");
console.log(first.href("__proto__"), second.href("__proto__"), first.href("missing"));
console.log(first.hasLink("__proto__"), second.hasLink("missing"));
console.log(Parser.parse(first.result()), Parser.parse(Lexer.lex("static", "/static")));

export {};

type Token = { text: string };
type Links = Record<string, { href: string; title: string }>;
type Tokens = Token[] & { links: Links };

function store(links: Links, label: string, href: string, remaining: number): void {
    if (remaining > 0) {
        store(links, label, href, remaining - 1);
        return;
    }
    links[label] = { href, title: "reference" };
}

class Tokenizer {
    reflink(label: string, links: Links): string {
        if (label === "__proto__") {
            const link = links["__proto__"];
            return link ? link.href : "missing";
        }
        const link = links[label];
        return link ? link.href : "missing";
    }
}

class Lexer {
    private tokens: Tokens;
    private tokenizer = new Tokenizer();

    constructor() {
        this.tokens = [] as unknown as Tokens;
        this.tokens.links = Object.create(null);
    }

    add(text: string, href: string): void {
        this.tokens.push({ text });
        store(this.tokens.links, text, href, 2);
    }

    href(label: string): string {
        return this.tokenizer.reflink(label, this.tokens.links);
    }

    owns(label: string): boolean {
        return Object.hasOwn(this.tokens.links, label);
    }
}

const first = new Lexer();
const second = new Lexer();
first.add("__proto__", "/first");
second.add("__proto__", "/second");
first.add("reference", "/path");
console.log(first.href("__proto__"), second.href("__proto__"), first.href("reference"));
console.log(first.owns("reference"), second.owns("reference"), second.href("reference"));

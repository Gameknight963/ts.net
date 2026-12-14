export {};

type Token = { text: string };
type Link = { href: string; title?: string };
type Links = Record<string, Link>;
type Tokens = Token[] & { links: Links };

function store(links: Links, label: string, href: string, remaining: number): void {
    if (remaining > 0) {
        store(links, label, href, remaining - 1);
        return;
    }
    links[label] = { href, title: label === "__proto__" ? undefined : observed("stored title", "reference") };
}

function outputLink(link: Link | undefined): string {
    if (!link) return "missing";
    const title = link.title || null;
    if (title === undefined) return "undefined title";
    return title === null ? "empty title " + link.href : link.href + " " + title;
}

function observed(field: string, value: string): string {
    console.log(field);
    return value;
}

class Tokenizer {
    reflink(label: string, links: Links): string {
        if (label === "__proto__") return outputLink(links["__proto__"]);
        const link = links[label];
        const selected = link;
        return outputLink(selected);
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
console.log(outputLink({ title: observed("title", ""), href: observed("href", "/inline") }));

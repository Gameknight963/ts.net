export {};

type Token = { text: string };
type Link = { href: string; title: string };
type Tokens = Token[] & { links: Record<string, Link> };

function appendPlain(items: Token[]): void {
    items.push({ text: "parser" });
}

function run(label: string): void {
    const tokens = [] as unknown as Tokens;
    tokens.links = Object.create(null);
    tokens.push({ text: "lexer" });
    const plain: Token[] = tokens;
    appendPlain(plain);
    tokens.links[label] = { href: "/path", title: "reference" };
    tokens.links["__proto__"] = { href: "/literal-key", title: "prototype" };
    const copy = tokens.slice();
    appendPlain(copy);
    console.log(tokens.length, copy.length, tokens[0].text, tokens[1].text, copy[2].text);
    if (tokens.links && Object.hasOwn(tokens.links, label)) console.log(tokens.links[label].href);
    console.log(tokens.links["__proto__"].href, Object.hasOwn(tokens.links, "missing"));
}

run("label");

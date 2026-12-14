export {};

type Token = { text: string };
type Tokens = Token[] & { links: Record<string, { href: string }> };

function run(label: string, href: string): void {
    const tokens = [] as unknown as Tokens;
    tokens.links = Object.create(null);
    tokens.push({ text: "lexer" });
    tokens.links[label] = { href };
    const plain: Token[] = tokens;
    console.log(plain.length, plain[0].text, tokens.links[label].href);
    console.log(Object.hasOwn(plain, "links"));
}

run("label", "/path");

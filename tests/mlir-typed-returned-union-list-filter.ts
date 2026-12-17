export {};

type Token =
    | { type: "text"; raw: string; text: string }
    | { type: "space"; raw: string };

function tokenize(text: string): Token[] {
    const tokens: Token[] = [];
    tokens.push({ type: "text", raw: text, text });
    tokens.push({ type: "space", raw: "\n\n" });
    return tokens;
}

const tokens = tokenize("heading");
const spaces = tokens.filter((token: Token): boolean => token.type === "space");
console.log(spaces.length, spaces[0].raw);

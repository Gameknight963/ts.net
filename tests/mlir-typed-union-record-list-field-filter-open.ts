export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string }
    | { [key: string]: any; type: string; raw: string; tokens?: Token[] };

function hasMultipleLines(tokens: Token[]): boolean {
    const spaces = tokens.filter((token: Token): boolean => token.type === "space");
    return spaces.length > 0 && spaces.some((token: Token): boolean => token.raw.length > 1);
}

console.log(hasMultipleLines([{ type: "space", raw: "\n\n" }]));

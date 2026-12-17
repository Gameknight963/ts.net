export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string };

const tokens: Token[] = [{ type: "space", raw: "\n\n" }];
const alias = tokens;
alias.push({ type: "text", raw: "hello", text: "hello" });

const spaces = tokens.filter((token: Token): boolean => token.type === "space");
const result = spaces.length > 0 && spaces.some((token: Token): boolean => token.raw === "\n\n");
console.log(tokens.length, spaces.length, result);

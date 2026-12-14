export {};

type Token = { type: "text"; raw: string } | { type: "br"; raw: string };
const tokens: Token[] = [
    { type: "text", raw: "one" },
    { type: "br", raw: "two" },
];
const alias: { type: string; raw: number | string }[] = tokens;
alias.push({ type: "numeric", raw: 42 });
for (const token of tokens) console.log(token.type, token.raw);

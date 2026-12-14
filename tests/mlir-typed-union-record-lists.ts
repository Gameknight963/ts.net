export {};

type Token = { type: "text"; raw: string } | { type: "br"; raw: string };
const tokens: Token[] = [
    { type: "text", raw: "one" },
    { raw: "two", type: "br" },
];
const alias = tokens;

for (const token of tokens) {
    if (token.type === "text") {
        token.raw = "changed";
        alias.push({ type: "br", raw: "three" });
    }
    console.log(token.type, token.raw);
}
console.log(alias[0].raw);

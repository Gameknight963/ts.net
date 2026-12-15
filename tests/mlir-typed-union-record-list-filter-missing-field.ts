export {};

type Token =
    | { kind: "space"; raw: string }
    | { kind: "custom"; text: string };

const pattern = /a/;
const tokens: Token[] = [
    { kind: "space", raw: "a" },
    { kind: "custom", text: "a" },
];
const selected = tokens.filter((token: Token): boolean => token.kind === "space");

console.log(selected.some((token: Token): boolean => "raw" in token && pattern.test(token.raw)));

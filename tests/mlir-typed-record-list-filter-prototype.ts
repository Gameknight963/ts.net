export {};

type Token = { raw: string };
const filter = Array.prototype.filter;
try {
    Array.prototype.filter = function () { return [{ raw: "custom" }]; } as typeof filter;
    const tokens: Token[] = [{ raw: "original" }];
    console.log(tokens.filter(token => token.raw.length > 0)[0].raw);
} finally {
    Array.prototype.filter = filter;
}

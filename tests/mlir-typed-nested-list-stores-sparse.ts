export {};

type Token = { raw: string; escaped: boolean };

function tokenize(): Token[] {
    const tokens: Token[] = [];
    tokens[2] = { raw: "present", escaped: true };
    return tokens;
}

const item: { tokens: Token[] } = { tokens: [] };
item.tokens = tokenize();
console.log(item.tokens.some((token, index) => {
    console.log(index, token.raw);
    return token.escaped;
}));

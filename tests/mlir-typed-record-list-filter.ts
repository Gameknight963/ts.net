export {};

type Token = { raw: string; escaped: boolean };

function tokenize(): Token[] {
    const tokens: Token[] = [];
    tokens.push({ raw: "skip", escaped: true }, { raw: "keep", escaped: false }, { raw: "longer", escaped: false });
    return tokens;
}

function filterField(): void {
    const item: { tokens: Token[] } = { tokens: [] };
    item.tokens = tokenize();
    const selected = item.tokens.filter((token, index) => (console.log("filter", index), !token.escaped));
    const first = selected[0];
    first.raw = "changed";
    console.log(selected.length, item.tokens.length, item.tokens[1].raw);
    console.log(selected.some((token, index) => (console.log("some", index), token.raw.length > 5)));
}

function filterLocal(): void {
    const tokens: Token[] = [{ raw: "skip", escaped: true }, { raw: "keep", escaped: false }];
    const selected = tokens.filter(token => !token.escaped);
    selected.push({ raw: "new", escaped: false });
    console.log(tokens[0].raw, selected[0].raw, selected[1].raw, tokens.length, selected.length);
}

filterField();
filterLocal();

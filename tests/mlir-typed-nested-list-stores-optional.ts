export {};

type Token = { raw: string };

function tokenize(text: string, enabled: boolean): Token[] | undefined {
    if (!enabled) return undefined;
    const tokens: Token[] = [];
    tokens.push({ raw: text });
    return tokens;
}

function check(enabled: boolean): void {
    const item: { tokens: Token[] | undefined } = { tokens: [] };
    item.tokens = tokenize("item", enabled);
    console.log(item.tokens?.[0].raw ?? "missing");
}

check(false);
check(true);

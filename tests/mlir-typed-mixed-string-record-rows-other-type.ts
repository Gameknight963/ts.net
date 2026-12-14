export {};

type Token = { raw: string | number };

function read(raw: number): string {
    const tokens: Token[] = [];
    tokens.push({ raw: "text" }, { raw });
    return tokens[0].raw + ":" + typeof tokens[1].raw;
}

console.log(read(7));

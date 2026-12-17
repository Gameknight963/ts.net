export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string }
    | { [key: string]: any; type: string; raw: string; tokens?: Token[] };

class Lexer {
    blockTokens(tokens: Token[] = []): Token[] {
        tokens.push({ type: "space", raw: "\n\n" });
        return tokens;
    }
}

const lexer = new Lexer();
const tokens = lexer.blockTokens();
const alias = tokens;
alias.push({ type: "text", raw: "hello", text: "hello" });

const spaces = tokens.filter((token: Token): boolean => token.type === "space");
const result = spaces.length > 0 && spaces.some((token: Token): boolean => token.raw === "\n\n");
console.log(tokens === alias, tokens !== alias, tokens !== spaces, tokens.length, spaces.length, result);

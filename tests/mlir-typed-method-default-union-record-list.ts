export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string };

class Tokenizer {
    tokens(items: Token[] = []): Token[] {
        items.push({ type: "space", raw: "\n\n" });
        return items;
    }
}

const tokenizer = new Tokenizer();
const first = tokenizer.tokens();
const second = tokenizer.tokens(undefined);
second.push({ type: "text", raw: "hello", text: "hello" });
const supplied: Token[] = [{ type: "text", raw: "existing", text: "existing" }];
const returned = tokenizer.tokens(supplied);
returned.push({ type: "text", raw: "again", text: "again" });
const spaces = second.filter((token: Token): boolean => token.type === "space");
console.log(first.length, second.length, supplied.length, returned.length, spaces.length, spaces[0].raw);

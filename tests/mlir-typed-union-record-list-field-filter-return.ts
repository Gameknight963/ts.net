export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string }
    | { [key: string]: any; type: string; raw: string; tokens?: Token[] };

type Rules = { other: { anyLine: RegExp } };

type List = { loose: boolean; items: { tokens: Token[] }[] };

class Lexer {
    blockTokens(tokens: Token[] = []): Token[] {
        tokens.push({ type: "space", raw: "\n\n" });
        return tokens;
    }
}

class Tokenizer {
    rules: Rules = { other: { anyLine: /\n.*\n/ } };

    check(list: List): void {
        for (const item of list.items) {
            if (!list.loose) {
                const spaces = item.tokens.filter((token: Token): boolean => token.type === "space");
                const hasMultipleLineBreaks = spaces.length > 0 &&
                    spaces.some((token: Token): boolean => this.rules.other.anyLine.test(token.raw));
                list.loose = hasMultipleLineBreaks;
            }
        }
    }
}

const list: List = {
    loose: false,
    items: [{ tokens: new Lexer().blockTokens() }],
};

type Entry = { raw: string };

class EntryBuilder {
    build(entries: Entry[] = []): Entry[] {
        entries.push({ raw: "created" });
        return entries;
    }
}

function checkReturnedDefaults(): void {
    const builder = new EntryBuilder();
    const first = builder.build();
    const second = builder.build();
    first.push({ raw: "first only" });
    const supplied: Entry[] = [{ raw: "provided" }];
    const returned = builder.build(supplied);
    supplied.push({ raw: "shared mutation" });
    console.log(first.length, second.length, returned.length, supplied.length,
        returned.some((entry: Entry): boolean => entry.raw === "provided"));
}
checkReturnedDefaults();

new Tokenizer().check(list);
console.log(list.loose);

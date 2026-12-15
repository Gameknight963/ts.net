export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string }
    | { [key: string]: any; type: string; raw: string; tokens?: Token[] };

type ListItem = {
    type: "list_item";
    raw: string;
    task: boolean;
    checked?: boolean;
    loose: boolean;
    text: string;
    tokens: Token[];
};

type List = {
    type: "list";
    raw: string;
    ordered: boolean;
    start: number | "";
    loose: boolean;
    items: ListItem[];
};

type Rules = { other: { anyLine: RegExp } };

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
    type: "list",
    raw: "",
    ordered: false,
    start: 1,
    loose: false,
    items: [
        {
            type: "list_item",
            raw: "",
            task: false,
            loose: false,
            text: "",
            tokens: [
                { type: "space", raw: "\n\n" },
                { type: "text", raw: "line", text: "line" },
            ],
        },
        {
            type: "list_item",
            raw: "",
            task: true,
            checked: false,
            loose: false,
            text: "task",
            tokens: [{ type: "space", raw: " " }],
        },
    ],
};

new Tokenizer().check(list);
console.log(list.loose, list.items[0].tokens.length, list.items[1].task);

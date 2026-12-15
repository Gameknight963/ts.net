export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string; text: string };

type ListItem = { type: "list_item"; raw: string; loose: boolean; tokens: Token[] };
type List = { loose: boolean; items: ListItem[] };
type Notice = { label: string; tokens: Token[] };

class TokenListChecker {
    check(list: List): boolean {
        for (const item of list.items) {
            const spaces = item.tokens.filter((token: Token): boolean => token.type === "space");
            if (spaces.length > 0 && spaces.some((token: Token): boolean => token.raw.length > 0)) {
                list.loose = true;
            }
        }
        return list.loose;
    }
}

const list: List = {
    loose: false,
    items: [{ type: "list_item", raw: "", loose: false, tokens: [{ type: "space", raw: "\n\n" }] }],
};
const notice: Notice = { label: "note", tokens: [{ type: "text", raw: "hello", text: "hello" }] };
console.log(new TokenListChecker().check(list), notice.tokens.some((token: Token): boolean => token.type === "text"));

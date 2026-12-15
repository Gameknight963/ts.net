export {};

type Token =
    | { type: "space"; raw: string }
    | { type: "text"; raw: string };
type ListItem = { tokens: Token[] };
type List = { items: ListItem[] };

class TokenListChecker {
    check(list: List, minimum: number, kind: string, enabled: boolean): boolean {
        for (const item of list.items) {
            const spaces = item.tokens.filter((token: Token): boolean =>
                token.type === kind && enabled && token.raw.length >= minimum);
            if (spaces.length > 0 && spaces.some((token: Token): boolean => enabled && token.raw.length > minimum))
                return true;
        }
        return false;
    }

    changedBetweenPredicates(list: List): boolean {
        for (const item of list.items) {
            let minimum = 1;
            const spaces = item.tokens.filter((token: Token): boolean =>
                token.type === "space" && token.raw.length >= minimum);
            minimum = 5;
            if (spaces.some((token: Token): boolean => token.raw.length > minimum)) return true;
        }
        return false;
    }
}

const list: List = {
    items: [{ tokens: [
        { type: "space", raw: "\n\n" },
        { type: "space", raw: "    " },
        { type: "text", raw: "ignored" },
    ] }],
};
const checker = new TokenListChecker();
console.log(checker.check(list, 1, "space", true), checker.check(list, 4, "space", true),
    checker.check(list, 1, "space", false), checker.changedBetweenPredicates(list));

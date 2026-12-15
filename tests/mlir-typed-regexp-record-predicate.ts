type Token = { type: string; raw: string };
type Rules = { other: { anyLine: RegExp } };

const rules: Rules = { other: { anyLine: /\n.*\n/ } };
const tokens: Token[] = [
    { type: "space", raw: "\n\n" },
    { type: "text", raw: "ignored" },
    { type: "space", raw: " " },
];

function hasMultipleLines(): boolean {
    const spaces = tokens.filter((token: Token): boolean => token.type === "space");
    return spaces.length > 0 && spaces.some((token: Token): boolean => rules.other.anyLine.test(token.raw));
}

console.log(hasMultipleLines());

class Scanner {
    rules: Rules = { other: { anyLine: /\n.*\n/ } };

    hasMultipleLines(input: Token[]): boolean {
        const spaces = input.filter((token: Token): boolean => token.type === "space");
        return spaces.length > 0 && spaces.some((token: Token): boolean => this.rules.other.anyLine.test(token.raw));
    }
}

console.log(new Scanner().hasMultipleLines(tokens));

export {};

type Rules = { other: { pattern: RegExp } };
const lower = { pattern: /(a)/ };
const upper = { pattern: /(a)/i };

function capture(text: string, rules: Rules): string {
    const other = rules.other;
    const match = text.match(other.pattern);
    if (!match) return "no match";
    const [, value] = match;
    return value;
}

console.log(capture("a", { other: lower }), capture("A", { other: upper }));
console.log(capture("A", { other: lower }));

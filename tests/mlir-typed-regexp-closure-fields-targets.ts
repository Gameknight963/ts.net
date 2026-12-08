export {};

type Rules = { heading: (indent: number) => RegExp };

function first(prefix: string): Rules["heading"] {
    return (indent: number): RegExp => new RegExp(`^${prefix}${indent}$`);
}

function second(prefix: string): Rules["heading"] {
    return (indent: number): RegExp => new RegExp(`^${prefix}${indent}x$`);
}

function matches(rules: Rules, text: string): boolean {
    return rules.heading(1).test(text);
}

const a = { heading: first("a") };
const b = { heading: second("b") };
console.log(matches(a, "a1"), matches(b, "b1"), matches(b, "b1x"));

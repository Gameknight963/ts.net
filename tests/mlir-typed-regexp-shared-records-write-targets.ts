export {};

type Rules = { heading: (indent: number) => RegExp };

function first(prefix: string): Rules["heading"] {
    return (indent: number): RegExp => new RegExp(`^${prefix}${indent}$`);
}

function second(prefix: string): Rules["heading"] {
    return (indent: number): RegExp => new RegExp(`^${prefix}${indent}x$`);
}

const original = { heading: first("a") };
const replacement = { heading: second("b") };
const rules = { block: original };
const saved = rules.block;
rules.block = replacement;
console.log(saved.heading(1).test("a1"), rules.block.heading(1).test("b1x"));

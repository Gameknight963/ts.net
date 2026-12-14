export {};

type Rules = { other: { pattern: RegExp } };

function count(text: string, rules: Rules): number {
    const alias = rules;
    alias.other = { pattern: /(a)/g };
    const match = text.match(rules.other.pattern);
    return match ? match.length : 0;
}

console.log(count("aaa", { other: { pattern: /(a)/ } }));

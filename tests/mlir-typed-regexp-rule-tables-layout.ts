export {};

type Rules = { heading: RegExp; create: (text: string) => RegExp };

function check(rules: Rules, text: string): boolean {
    return rules.create(text).test(text);
}

const first: Rules = { heading: /^#/, create: (text: string): RegExp => new RegExp(text) };
const second: Rules = { heading: /^#/, create: (text: string): RegExp => new RegExp(text + "!") };
console.log(check(first, "title"), check(second, "title"));

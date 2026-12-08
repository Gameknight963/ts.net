export {};

type Rules = { block: { heading: RegExp } };
function heading(rules: Rules, input: string): boolean {
    return rules.block.heading.test(input);
}

const rules = { block: { heading: /^#/ } };
console.log(heading(rules, "# title"));
const fake = { test: (input: string): boolean => input === "plain" } as unknown as RegExp;
console.log(heading({ block: { heading: fake } }, "plain"));

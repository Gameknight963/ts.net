export {};

const rules = { block: { heading: /^#/ } };
const alias = rules.block;
console.log(rules.block.heading.test("# title"));
alias.heading = /^plain/;
console.log(rules.block.heading.test("# title"));
console.log(rules.block.heading.test("plain"));

export {};

const rules = { letter: /a/g };
rules.letter.lastIndex = 2;
const match = "axxa".match(rules.letter);
console.log(match?.[1], match?.index, rules.letter.lastIndex);

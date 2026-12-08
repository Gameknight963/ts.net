export {};

function patternText(label: string, pattern: string): string {
    console.log(label);
    return pattern;
}

type Rules = { block: { heading: RegExp; separator: RegExp } };

function readBeforeInitialization(): boolean {
    return checkHeading(rules, "aba");
}

try { console.log(readBeforeInitialization()); }
catch { console.log("uninitialized"); }

const shared = new RegExp(patternText("first", "a"), "g");
const rules: Rules = {
    block: {
        separator: new RegExp(patternText("second", "-")),
        heading: new RegExp(patternText("third", "a"), "g"),
    },
};
const alternate: Rules = { block: { heading: shared, separator: /-/ } };

function checkRule(rule: RegExp, input: string): boolean {
    return rule.exec(input) !== null;
}

function checkHeading(source: Rules, input: string): boolean {
    const block = source.block;
    return checkRule(block.heading, input);
}

const block = rules.block;
const sameRegex = block.heading;
console.log(checkHeading(rules, "aba"));
console.log(sameRegex.lastIndex);
console.log(checkRule(rules.block.heading, "aba"));
console.log(sameRegex.lastIndex);
console.log(checkHeading(rules, "aba"));
console.log(sameRegex.lastIndex);
console.log(checkHeading(alternate, "ba"));
console.log(shared.lastIndex);
alternate.block.heading.lastIndex = 1;
console.log(shared.lastIndex);
console.log(block.separator.test("-"));

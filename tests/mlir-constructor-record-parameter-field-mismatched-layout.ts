type Rules = { other: { anyLine: RegExp } };

class Scanner {
    rules!: Rules;

    constructor(rules: Rules) {
        this.rules = rules;
    }

    matches(value: string): boolean {
        return this.rules.other.anyLine.test(value);
    }
}

const firstRules = { other: { anyLine: new RegExp('x') }, firstOnly: 1 };
const secondRules = { other: { anyLine: new RegExp('y') }, secondOnly: 2 };
const first = new Scanner(firstRules);
const second = new Scanner(secondRules);
console.log(first.matches('x'), second.matches('y'));

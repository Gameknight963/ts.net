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

const ScannerAlias = Scanner;
const scanner = new ScannerAlias({ other: { anyLine: new RegExp('x') } });
console.log(scanner.matches('x'));

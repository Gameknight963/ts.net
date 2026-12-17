export {};

type Token = { raw: string; active: boolean };
type Rules = { pattern: RegExp };

class Scanner {
    rules!: Rules;
}

class Processor {
    scanner = new Scanner();

    constructor(rules: Rules) {
        this.scanner.rules = rules;
    }

    scan(rows: Token[]): boolean {
        const active = rows.filter((row: Token): boolean => row.active);
        return active.some((row: Token): boolean => this.scanner.rules.pattern.test(row.raw));
    }

    lastIndex(): number {
        return this.scanner.rules.pattern.lastIndex;
    }
}

const firstRules: Rules = { pattern: /a/g };
const secondRules: Rules & { label: string } = { pattern: /b/g, label: "extra" };
const first = new Processor(firstRules);
const second = new Processor(secondRules);
const rows: Token[] = [{ raw: "ba", active: true }, { raw: "x", active: false }];
console.log(first.scan(rows), first.lastIndex(), firstRules.pattern.lastIndex,
    second.scan(rows), second.lastIndex(), secondRules.pattern.lastIndex);

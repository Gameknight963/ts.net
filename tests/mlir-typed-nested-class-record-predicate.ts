export {};

type Token = { raw: string; active: boolean };
type Rules = { pattern: RegExp };

class Scanner {
    rules!: Rules;
}

class Processor {
    scanner = new Scanner();

    constructor() {
        const rules = { pattern: /a/g };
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

const processor = new Processor();
const rows: Token[] = [{ raw: "ba", active: true }, { raw: "x", active: false }];
console.log(processor.scan(rows), processor.lastIndex(), processor.scan(rows), processor.lastIndex());

export {};

type Rules = { pattern: RegExp };

class Scanner {
    rules!: Rules;
}

class Processor {
    scanner = new Scanner();

    constructor(rules: Rules) {
        this.scanner.rules = rules;
    }

    test(value: string): boolean {
        return this.scanner.rules.pattern.test(value);
    }
}

const rules: Rules = { pattern: /a/g };
const processor = new Processor(rules);
rules.pattern = /b/g;
console.log(processor.test("b"), processor.test("a"), rules.pattern.lastIndex);

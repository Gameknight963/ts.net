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

const createProcessor = Processor;
const processor = new createProcessor({ pattern: /x/ });
console.log(processor.test("x"));

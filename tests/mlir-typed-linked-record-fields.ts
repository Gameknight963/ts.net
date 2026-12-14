export {};

type Rules = { enabled: boolean; count: number };

class Tokenizer {
    rules!: Rules;

    enabled(): boolean { return this.rules.enabled; }
    total(): number { return this.rules.count; }
    increment(): void { this.rules.count += 1; }
    reset(): void { this.rules.count = initialCount(); }
}

function initialCount(): number {
    console.log("reset value");
    return 0;
}

class Lexer {
    private tokenizer: Tokenizer;

    constructor(enabled: boolean, count: number) {
        this.tokenizer = new Tokenizer();
        const rules: Rules = { enabled, count };
        this.tokenizer.rules = rules;
        rules.count += 2;
    }

    enabled(): boolean { return this.tokenizer.enabled(); }
    total(): number { return this.tokenizer.total(); }
    increment(): void { this.tokenizer.increment(); }
}

const empty = new Tokenizer();
try { console.log(empty.total()); }
catch { console.log("read before setup"); }
try { empty.reset(); }
catch { console.log("write before setup"); }

const first = new Lexer(true, 4);
const second = new Lexer(false, 9);
console.log(first.enabled(), first.total(), second.enabled(), second.total());
first.increment();
console.log(first.total(), second.total());

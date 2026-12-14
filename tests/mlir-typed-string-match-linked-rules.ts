export {};

type Rules = { other: { pattern: RegExp }; mode: boolean };
const pattern = /(a)/i;
const other = { pattern };

class Tokenizer {
    rules!: Rules;

    capture(text: string): string {
        const match = text.match(this.rules.other.pattern);
        if (!match) return "no match";
        return match[0] + ":" + match.length;
    }

    index(): number {
        return this.rules.other.pattern.lastIndex;
    }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(mode: boolean) {
        const rules: Rules = { other, mode };
        this.tokenizer.rules = rules;
    }

    capture(text: string): string {
        return this.tokenizer.capture(text);
    }

    index(): number {
        return this.tokenizer.index();
    }
}

try {
    new Tokenizer().capture("aaa");
} catch {
    console.log("rules not initialized");
}

pattern.lastIndex = 2;
const first = new Lexer(true);
const second = new Lexer(false);
console.log(first.capture("aaa"), second.capture("A"), first.index(), second.index());
console.log(second.capture("aaa"), first.index(), second.index());

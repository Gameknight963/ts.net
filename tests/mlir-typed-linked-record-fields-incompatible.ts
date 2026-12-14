export {};

type Rules = { enabled: boolean; label?: string };

class Tokenizer {
    rules!: Rules;
    enabled(): boolean { return this.rules.enabled; }
}

class Lexer {
    private tokenizer: Tokenizer;

    constructor(enabled: boolean) {
        this.tokenizer = new Tokenizer();
        this.tokenizer.rules = { enabled };
        if (enabled) this.tokenizer.rules = { enabled: false, label: "#" };
    }

    enabled(): boolean { return this.tokenizer.enabled(); }
}

console.log(new Lexer(true).enabled(), new Lexer(false).enabled());

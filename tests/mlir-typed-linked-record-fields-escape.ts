export {};

type Rules = { enabled: boolean };

class Tokenizer {
    rules!: Rules;
    enabled(): boolean { return this.rules.enabled; }
}

class Lexer {
    tokenizer: Tokenizer;

    constructor(enabled: boolean) {
        this.tokenizer = new Tokenizer();
        this.tokenizer.rules = { enabled };
    }
}

console.log(new Tokenizer().rules === undefined);
const lexer = new Lexer(true);
console.log(lexer.tokenizer.rules.enabled);

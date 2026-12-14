export {};

type Group = { allow: boolean; label?: string };
type Rules = { main: Group };

const profiles = { basic: { allow: true }, strict: { allow: false, label: "#" } };

class Tokenizer {
    rules!: Rules;
    scan(): boolean { return this.rules.main.allow; }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(strict: boolean) {
        const rules: Rules = { main: profiles.basic };
        if (strict) rules.main = profiles.strict;
        this.tokenizer.rules = rules;
    }

    scan(): boolean { return this.tokenizer.scan(); }
}

console.log(new Lexer(false).scan(), new Lexer(true).scan());

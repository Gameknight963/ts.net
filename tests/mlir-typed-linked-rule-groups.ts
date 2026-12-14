export {};

type Group = { allow: boolean };
type Rules = { main: Group };

class Tokenizer {
    rules!: Rules;
    scan(): boolean { return this.rules.main.allow; }
    toggle(): void { this.rules.main.allow = !this.rules.main.allow; }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(strict: boolean) {
        const rules: Rules = { main: profiles.basic };
        if (strict) rules.main = profiles.strict;
        this.tokenizer.rules = rules;
    }

    scan(): boolean { return this.tokenizer.scan(); }
    toggle(): void { this.tokenizer.toggle(); }
}

try { console.log(new Lexer(false).scan()); }
catch { console.log("profiles not initialized"); }

const profiles = { basic: { allow: true }, strict: { allow: false } };
const first = new Lexer(false);
const second = new Lexer(false);
const strict = new Lexer(true);

console.log(first.scan(), second.scan(), strict.scan());
first.toggle();
console.log(profiles.basic.allow, first.scan(), second.scan(), strict.scan());
profiles.strict.allow = true;
console.log(first.scan(), second.scan(), strict.scan());

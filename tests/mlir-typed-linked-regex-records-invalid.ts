export {};

class Tokenizer {
    rules!: { pattern: RegExp };
    scan(input: string): boolean { return this.rules.pattern.test(input); }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor() { this.tokenizer.rules = { pattern: /a/ }; }
    clear(): void { this.tokenizer.rules.pattern = undefined as unknown as RegExp; }
    scan(input: string): boolean { return this.tokenizer.scan(input); }
}

const lexer = new Lexer();
console.log(lexer.scan("a"));
lexer.clear();
try { console.log(lexer.scan("a")); }
catch { console.log("no regex"); }

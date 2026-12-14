export {};

class Tokenizer {
    total: number;
    constructor(total: number) { this.total = total; }
    scan(amount: number): number { return this.total += amount; }
}

class ReverseTokenizer {
    total: number;
    constructor(total: number) { this.total = total; }
    scan(amount: number): number { return this.total -= amount; }
}

class Lexer {
    tokenizer = new Tokenizer(10);
    lex(length: number): number { return this.tokenizer.scan(length); }
}

const lexer = new Lexer();
console.log(lexer.lex(3));
lexer.tokenizer = new ReverseTokenizer(10);
console.log(lexer.lex(3));

export {};

class Tokenizer {
    lexer!: Lexer;
    scan(bytes: number): number { return this.lexer.bump(bytes); }
}

class Lexer {
    readonly tokenizer = new Tokenizer();
    total: number = 0;
    constructor() { this.tokenizer.lexer = this; }
    bump(bytes: number): number { return this.total += bytes; }
    lex(bytes: number): number { return this.tokenizer.scan(bytes); }
}

const lexer = new Lexer();
console.log(lexer.lex(3));
lexer.tokenizer.lexer = { bump: (bytes: number): number => -bytes } as unknown as Lexer;
console.log(lexer.lex(5), lexer.total);

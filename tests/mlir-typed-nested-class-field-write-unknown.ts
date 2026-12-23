export {};

class Lexer {
    value(): number { return 7; }
}

class Tokenizer {
    lexer!: Lexer;
    value(): number { return this.lexer.value(); }
}

function assign(target: Tokenizer, value: any): void {
    target.lexer = value;
}

const tokenizer = new Tokenizer();
assign(tokenizer, new Lexer());
console.log(tokenizer.value());

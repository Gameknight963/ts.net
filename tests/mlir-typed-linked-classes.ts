export {};

class Tokenizer {
    lexer!: Lexer;
    scan(bytes: number): number { return forward(this.lexer, observe(bytes)); }
}

class Lexer {
    readonly tokenizer: Tokenizer;
    total: number = 0;
    constructor() {
        this.tokenizer = new Tokenizer();
        this.tokenizer.lexer = this;
    }
    bump(bytes: number): number { return this.total += bytes; }
    lex(bytes: number): number { return this.tokenizer.scan(bytes); }
}

function observe(bytes: number): number {
    console.log("argument", bytes);
    return bytes;
}
function forward(lexer: Lexer, bytes: number): number { return emit(lexer, bytes); }
function emit(lexer: Lexer, bytes: number): number { return lexer.bump(bytes); }

const first = new Lexer();
const second = new Lexer();
console.log(first.lex(3), second.lex(1), first.tokenizer.scan(5), first.total, second.total);
first.tokenizer.lexer = second;
console.log(first.lex(2), first.total, second.total);
try { new Tokenizer().scan(7); }
catch { console.log("unset link"); }

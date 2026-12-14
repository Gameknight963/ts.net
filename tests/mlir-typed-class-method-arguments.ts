export {};

class Tokenizer {
    lexer!: Lexer;
    total: number = 0;
    read(amount: number): number { return this.lexer.accept(this, observe(amount)); }
    count(amount: number): number { return this.total += amount; }
    readOwner(amount: number): number { return this.useOwner(this.lexer, observe(amount)); }
    useOwner(lexer: Lexer, amount: number): number { return lexer.bump(amount); }
}

class Lexer {
    private tokenizer = new Tokenizer();
    total: number = 0;
    constructor() { this.tokenizer.lexer = this; }
    accept(tokenizer: Tokenizer, amount: number): number {
        return this.total += tokenizer.count(amount);
    }
    read(amount: number): number { return this.tokenizer.read(amount); }
    bump(amount: number): number { return this.total += amount; }
}

function observe(amount: number): number {
    console.log("argument", amount);
    return amount;
}

const lexer = new Lexer();
const other = new Tokenizer();
console.log(lexer.read(3), lexer.accept(other, 7), lexer.read(4), other.total);
console.log(new Lexer().accept(other, 2));
try { new Tokenizer().read(9); }
catch { console.log("missing lexer"); }
try { other.readOwner(8); }
catch { console.log("missing argument"); }

export {};

let seeds: number = 0;
function seed(): number { return ++seeds; }

class Lexer {
    readonly tokenizer = new Tokenizer(seed());
    lex(length: number): number { return this.tokenizer.scan(length); }
}

try { new Lexer().lex(1); }
catch { console.log("tokenizer not initialized", seeds); }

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

class Pair {
    readonly forward = new Tokenizer(10);
    readonly reverse = new ReverseTokenizer(10);
    scan(amount: number): number { return this.forward.scan(amount) - this.reverse.scan(amount); }
}

const first = new Lexer();
const second = new Lexer();
console.log(first.lex(3), second.lex(1), first.lex(5), seeds);
console.log(new Pair().scan(2));
const entries: Lexer[] = [new Lexer()];
console.log(entries[0].tokenizer.scan(2));
try { console.log(entries[1].tokenizer.scan(2)); }
catch { console.log("missing owner"); }

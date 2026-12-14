export {};

class Tokenizer {
    lexer!: Lexer;

    prototypeFirst(): boolean {
        return Lexer.prototype.scan === this.lexer.scan;
    }
    instanceFirst(): boolean {
        return this.lexer.scan === Lexer.prototype.scan;
    }
}
class Lexer {
    private tokenizer = new Tokenizer();
    constructor() {
        this.tokenizer.lexer = this;
    }
    scan(): number { return 1; }
    check(): boolean {
        return this.tokenizer.prototypeFirst() && this.tokenizer.instanceFirst();
    }
}
const unattached = new Tokenizer();
console.log(new Lexer().check());
try { unattached.prototypeFirst(); }
catch { console.log("missing receiver, prototype first"); }
try { unattached.instanceFirst(); }
catch { console.log("missing receiver, instance first"); }

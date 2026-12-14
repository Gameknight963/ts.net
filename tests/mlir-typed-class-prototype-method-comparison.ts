export {};

class Tokenizer {
    paragraph(): string { return "text"; }
    del(): boolean { return false; }
}
class Lexer {
    private tokenizer = new Tokenizer();
    check(): boolean {
        return this.tokenizer.del === Tokenizer.prototype.del &&
            Tokenizer.prototype.paragraph === this.tokenizer.paragraph;
    }
}
const token = new Tokenizer();
console.log(token.paragraph === Tokenizer.prototype.paragraph,
    Tokenizer.prototype.del !== token.del, new Lexer().check());

function editCapture(): string {
    const match = /(a)/.exec("a")!;
    match[2] = "edited";
    return match[2];
}
console.log(editCapture());

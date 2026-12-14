export {};

class Tokenizer {
    paragraph(): string { return "text"; }
}

const token = new Tokenizer();
console.log(token.paragraph === Tokenizer.prototype.paragraph);
token.paragraph = () => "custom";
console.log(token.paragraph === Tokenizer.prototype.paragraph, token.paragraph());
const captured = Tokenizer.prototype;
Tokenizer.prototype.paragraph = token.paragraph;
console.log(captured.paragraph === token.paragraph, token.paragraph());

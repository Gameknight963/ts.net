export {};

const patterns = { first: /a/g, second: /b/g };

class Tokenizer {
    rules!: { word: RegExp };
    scan(text: string): boolean { return this.rules.word.test(text); }
}

const tokenizer = new Tokenizer();
tokenizer.rules = { word: patterns.first };
console.log(tokenizer.scan("a"), patterns.first.lastIndex, patterns.second.lastIndex);
tokenizer.rules = { word: patterns.second };
console.log(tokenizer.scan("b"), patterns.first.lastIndex, patterns.second.lastIndex);

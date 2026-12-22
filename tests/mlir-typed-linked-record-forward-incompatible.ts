type Rules = { other: { anyLine: RegExp } };
type Options = { rules: Rules };

class Tokenizer {
    rules!: Rules;
    check(raw: string): boolean { return this.rules.other.anyLine.test(raw); }
}

class Lexer {
    options: Options;
    tokenizer: Tokenizer;
    constructor(options: Options) {
        this.options = options;
        this.tokenizer = new Tokenizer();
        this.tokenizer.rules = this.options.rules;
    }
}

const first = { other: { anyLine: /\n.*\n/ } };
const second = { other: { anyLine: /x/ }, extra: 'visible' };
console.log(new Lexer({ rules: first }).tokenizer.check('\n\n'));
console.log(new Lexer({ rules: second }).tokenizer.check('\n\n'));

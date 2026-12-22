type Rules = { other: { anyLine: RegExp } };
type Options = { rules: Rules };
const defaults: Options = { rules: { other: { anyLine: /\n.*\n/ } } };

class Tokenizer {
    rules!: Rules;

    hasMultipleLineBreaks(items: { type: string; raw: string }[]): boolean {
        const spacers = items.filter((item: { type: string; raw: string }): boolean => item.type === 'space');
        return spacers.length > 0 && spacers.some((item: { type: string; raw: string }): boolean => this.rules.other.anyLine.test(item.raw));
    }
}

class Lexer {
    options: Options;
    tokenizer: Tokenizer;

    constructor(options?: Options) {
        this.options = options || defaults;
        this.tokenizer = new Tokenizer();
        this.tokenizer.rules = this.options.rules;
    }
}

const items = [
    { type: 'space', raw: '\n\n' },
    { type: 'text', raw: 'x' },
];
const lexer = new Lexer();
console.log(lexer.tokenizer.hasMultipleLineBreaks(items));
const originalRules = lexer.options.rules;
originalRules.other.anyLine = /never/;
console.log(lexer.tokenizer.hasMultipleLineBreaks(items));
lexer.options.rules = { other: { anyLine: /\n.*\n/ } };
console.log(lexer.tokenizer.hasMultipleLineBreaks(items));

const second = new Lexer({ rules: { other: { anyLine: /\n/ } } });
console.log(second.tokenizer.hasMultipleLineBreaks(items));

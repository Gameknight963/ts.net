type Rules = { other: { anyLine: RegExp } };
type Options = { tokenizer?: Scanner; gfm?: boolean };
const defaults: Options = {};
const rules: Rules = { other: { anyLine: /x/ } };

class Scanner {
    options!: Options;
    lexer!: Lexer;
    rules!: Rules;
    has(items: { type: string; raw: string }[]): boolean {
        const spacers = items.filter((item: { type: string; raw: string }): boolean => item.type === 'space');
        return spacers.length > 0 && spacers.some((item: { type: string; raw: string }): boolean => this.rules.other.anyLine.test(item.raw));
    }
}

class Lexer {
    options: Options;
    tokenizer: Scanner;
    constructor(options?: Options) {
        this.options = options || defaults;
        this.options.tokenizer = this.options.tokenizer || new Scanner();
        this.tokenizer = this.options.tokenizer;
        this.tokenizer.options = this.options;
        this.tokenizer.lexer = this;
        this.tokenizer.rules = rules;
    }
}

const first: Options = { gfm: false };
const second = { gfm: true, extra: 'visible' };
console.log(new Lexer(first).tokenizer.has([{ type: 'space', raw: 'x' }]));
console.log(new Lexer(second).tokenizer.has([{ type: 'space', raw: 'y' }]));

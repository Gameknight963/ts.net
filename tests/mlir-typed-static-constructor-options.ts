export {};

type Options = { separator: string };
const defaults: Options = { separator: "," };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    render(words: string[]): string { return words.join(this.options.separator); }

    static parse(words: string[], options?: Options): string {
        const parser = new Parser(options);
        return parser.render(words);
    }

    static parseInline(words: string[], options?: Options): unknown {
        const parser = new Parser(options);
        if (words.length === 0) return false;
        return parser.render(words);
    }
}

const parse = Parser.parse;
const words: string[] = ["one", "two"];
console.log(Parser.parse(words), Parser.parse(words, { separator: ":" }));
console.log(parse(words, undefined), parse(words, { separator: "-" }));

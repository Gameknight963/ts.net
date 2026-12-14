export {};

type Options = { separator: string };
const defaults: Options = { separator: "," };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    render(words: string[]): string { return words.join(this.options.separator); }

    static parseInline(words: string[], options?: Options): unknown {
        const parser = new Parser(options);
        if (words.length === 0) return false;
        return parser.render(words);
    }
}

const parse = Parser.parseInline;
console.log(parse([]), parse(["one", "two"], { separator: ":" }));

export {};

type Options = { prefix: string };
const defaults: Options = { prefix: "default" };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    render(text: string): string { return this.options.prefix + ":" + text; }
    static parse(text: string, options?: Options): string {
        const parser = new Parser(options);
        return parser.render(text);
    }
}

const options: Options = { prefix: "custom" };
console.log(Parser.parse("one", options), Object.keys(options).join(","));

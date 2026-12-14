export {};

type Options = { prefix: string; renderer?: Renderer | null };
const defaults: Options = { prefix: "default", renderer: null };

class Parser {
    private options: Options;
    private renderer: Renderer;

    constructor(options?: Options) {
        this.options = options || defaults;
        this.options.renderer = this.options.renderer || new Renderer();
        this.renderer = this.options.renderer;
        this.renderer.options = this.options;
    }

    render(text: string): string { return this.renderer.render(text); }

    static parse(text: string, options?: Options): string {
        const parser = new Parser(options);
        return parser.render(text);
    }
}

class Renderer {
    options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    render(text: string): string { return this.options.prefix + ":" + text; }
}

const options: Options = { prefix: "custom" };
const parse = Parser.parse;
console.log(Parser.parse("one"), parse("two", options));
options.prefix = "changed";
console.log(Parser.parse("three", options), parse("four", undefined));

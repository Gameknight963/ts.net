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
}

class Renderer {
    options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    render(text: string): string { return this.options.prefix + ":" + text; }
}

const defaultsParser = new Parser();
const supplied: Options = { prefix: "custom" };
const customParser = new Parser(supplied);
console.log(defaultsParser.render("one"), customParser.render("two"));
supplied.prefix = "changed";
console.log(defaultsParser.render("three"), customParser.render("four"));

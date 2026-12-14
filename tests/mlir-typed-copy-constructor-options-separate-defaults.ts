export {};

type Options = { prefix: string; renderer?: Renderer | null };
function makeDefaults(): Options { return { prefix: "default", renderer: null }; }
const renderDefaults: Options = makeDefaults();
const parseDefaults: Options = makeDefaults();

class Renderer {
    options: Options;
    constructor(options?: Options) { this.options = options || renderDefaults; }
    render(text: string): string { return this.options.prefix + ":" + text; }
}

class Parser {
    private options: Options;
    private renderer: Renderer;
    constructor(options?: Options) {
        this.options = options || parseDefaults;
        this.options.renderer = this.options.renderer || new Renderer();
        this.renderer = this.options.renderer;
        this.renderer.options = this.options;
    }
    render(text: string): string { return this.renderer.render(text); }
}

const parser = new Parser();
parseDefaults.prefix = "parser";
renderDefaults.prefix = "renderer";
console.log(parser.render("text"), new Renderer().render("text"));

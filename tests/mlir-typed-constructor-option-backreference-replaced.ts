export {};

class Renderer {
    parser!: Parser;
    render(): string { return this.parser.text(); }
}

class Replacement {
    parser!: Parser;
    render(): string { return "replacement " + this.parser.text(); }
}

type Options = { renderer?: Renderer | null };
const defaults: Options = {};

class Parser {
    private options: Options;
    private renderer: Renderer;

    constructor(options?: Options) {
        this.options = options || defaults;
        this.options.renderer = this.options.renderer || new Renderer();
        this.renderer = this.options.renderer;
        this.renderer.parser = this;
    }

    replace(): void {
        this.renderer = new Replacement();
        this.renderer.parser = this;
    }
    text(): string { return "text"; }
    render(): string { return this.renderer.render(); }
}

const parser = new Parser();
console.log(parser.render());
parser.replace();
console.log(parser.render());

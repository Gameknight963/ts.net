export {};

class Renderer {
    parser!: Parser;
    render(value: string): string { return this.parser.decorate(value); }
}

type Options = { renderer?: Renderer | null };
const defaults: Options = { renderer: null };

class Parser {
    private label: string;
    private options: Options;
    private renderer: Renderer;

    constructor(label: string, options?: Options) {
        this.label = label;
        this.options = options || defaults;
        this.options.renderer = this.options.renderer || new Renderer();
        this.renderer = this.options.renderer;
        this.renderer.parser = this;
    }

    decorate(value: string): string { return this.label + ":" + value; }
    render(value: string): string { return this.renderer.render(value); }
}

const first = new Parser("first");
console.log(first.render("one"));
const second = new Parser("second");
console.log(first.render("two"), second.render("three"));
const separate = new Parser("separate", {});
console.log(separate.render("four"), first.render("five"));

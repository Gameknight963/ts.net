export {};

class Renderer {
    render(value: string): string { return "[" + value + "]"; }
}

type Options = { renderer?: Renderer | null };
const defaults: Options = { renderer: null };

class Parser {
    private options: Options;
    private renderer: Renderer;
    constructor(options?: Options) {
        this.options = options || defaults;
        this.options.renderer = this.options.renderer || new Renderer();
        this.renderer = this.options.renderer;
    }
    render(value: string): string { return this.renderer.render(value); }
}

console.log(defaults.renderer === null, defaults.renderer === undefined);
console.log(new Parser().render("value"));
console.log(defaults.renderer === null, defaults.renderer === undefined);

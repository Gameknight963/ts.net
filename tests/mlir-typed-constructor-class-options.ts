export {};

type Options = { renderer?: Renderer | null };
function makeDefaults(): Options { return { renderer: null }; }
const defaults: Options = makeDefaults();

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

try {
    console.log(new Parser().render("too early"));
} catch {
    console.log("renderer TDZ");
}

class Renderer {
    private count: number;
    constructor() {
        this.count = 0;
        console.log("new renderer");
    }
    render(value: string): string {
        this.count++;
        return value + ":" + this.count;
    }
}

const first = new Parser();
const second = new Parser();
console.log(first.render("first"), second.render("second"));
console.log(new Parser({}).render("omitted"));
console.log(new Parser({ renderer: undefined }).render("undefined"));
console.log(new Parser({ renderer: null }).render("null"));
console.log(first.render("still shared"));

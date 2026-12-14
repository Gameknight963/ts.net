export {};

type Render = (this: { parser: Parser }, text: string) => string;
type Options = { extensions?: { renderers: { text: Render } } | null };
const defaults: Options = { extensions: null };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    stamp(text: string): string { return "[" + text + "]"; }
    render(text: string): string {
        const rendererExt = this.options.extensions?.renderers;
        if (rendererExt && Object.hasOwn(rendererExt, "text") && rendererExt.text) {
            const result = rendererExt.text.call({ parser: this }, text);
            return result;
        } else if (text === "else") {
            return "else arm";
        }
        return this.stamp(text);
    }
}

console.log(new Parser().render("default"), new Parser({}).render("omitted"));
console.log(new Parser({ extensions: null }).render("explicit"), new Parser().render("else"));

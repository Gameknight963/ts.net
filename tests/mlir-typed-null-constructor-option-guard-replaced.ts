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
            return rendererExt.text.call({ parser: this }, text);
        }
        return this.stamp(text);
    }
}

const options: Options = { extensions: null };
const parser = new Parser(options);
console.log(parser.render("before"));
options.extensions = { renderers: { text(value: string): string { return "extension " + this.parser.stamp(value); } } };
console.log(parser.render("after"));

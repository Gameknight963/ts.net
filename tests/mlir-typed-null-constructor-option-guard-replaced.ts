export {};

type Render = (this: { parser: Parser }, text: string) => string;
type Options = { extensions?: { renderers: { text: Render }; filters?: Render[] } | null };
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
    renderDirect(text: string): string {
        if (this.options.extensions?.filters?.some((filter) => filter.call({ parser: this }, text))) {
            return "extension";
        }
        return this.stamp(text);
    }
    renderCoalesced(text: string): string {
        return this.options.extensions?.renderers.text.call({ parser: this }, observe("argument", text))
            ?? observe("fallback", this.stamp(text));
    }
}

function observe(kind: string, text: string): string {
    console.log(kind, text);
    return text;
}

const options: Options = { extensions: null };
const parser = new Parser(options);
console.log(parser.render("before"));
console.log(parser.renderDirect("before"));
console.log(parser.renderCoalesced("before"));
options.extensions = {
    renderers: { text(value: string): string { return "extension " + this.parser.stamp(value); } },
    filters: [function (this: { parser: Parser }, value: string): string { return this.parser.stamp(value); }],
};
console.log(parser.render("after"));
console.log(parser.renderDirect("after"));
console.log(parser.renderCoalesced("after"));

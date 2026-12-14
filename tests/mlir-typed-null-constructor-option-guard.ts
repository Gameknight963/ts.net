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
            const result = rendererExt.text.call({ parser: this }, text);
            return result;
        } else if (text === "else") {
            return "else arm";
        }
        return this.stamp(text);
    }
    renderDirect(text: string): string {
        if (this.options.extensions?.filters?.some((filter) => filter.call({ parser: this }, observe(text)))) {
            return "extension";
        } else if (text === "else") {
            return "else arm";
        }
        const live = () => text + "!";
        return this.stamp(live());
    }
    renderCoalesced(text: string): string {
        return this.options.extensions?.renderers.text.call({ parser: this }, observe(text))
            ?? fallback(this.stamp(text));
    }
}

function observe(text: string): string {
    console.log("extension argument", text);
    return text;
}

function fallback(text: string): string {
    console.log("fallback", text);
    return text;
}

console.log(new Parser().render("default"), new Parser({}).render("omitted"));
console.log(new Parser({ extensions: null }).render("explicit"), new Parser().render("else"));
console.log(new Parser().renderDirect("fallback"), new Parser({}).renderDirect("omitted"));
console.log(new Parser({ extensions: null }).renderDirect("else"));
console.log(new Parser().renderCoalesced("default"), new Parser({}).renderCoalesced("omitted"));
console.log(new Parser({ extensions: null }).renderCoalesced("explicit"));

export {};

function argument(value: string): string {
    console.log(value);
    return value;
}

class HtmlRenderer {
    render(text: string): string { return "<" + text + ">"; }
}

class TextRenderer {
    parser!: Parser;
    render(text: string): string { return this.parser.decorate(text); }
}

class Parser {
    private renderer = new HtmlRenderer();
    textRenderer?: TextRenderer;
    constructor(useText: boolean) {
        if (useText) {
            this.textRenderer = new TextRenderer();
            this.textRenderer.parser = this;
        }
    }
    decorate(text: string): string { return "[" + text + "]"; }
    parseInline(text: string, renderer: HtmlRenderer | TextRenderer = this.renderer, suffix: string): string {
        return renderer.render(text) + suffix;
    }
    parse(text: string): string {
        return this.parseInline(argument(text), this.textRenderer, argument("tail"));
    }
}

console.log(new Parser(false).parse("missing"));
console.log(new Parser(true).parse("present"));

export {};

class HtmlRenderer {
    render(text: string): string { return "<" + text + ">"; }
}

class TextRenderer {
    parser!: Parser;
    render(text: string): string { return "[" + text + "]"; }
}

class Parser {
    private renderer = new HtmlRenderer();
    textRenderer?: TextRenderer;
    constructor() {
        this.textRenderer = new TextRenderer();
        this.textRenderer.parser = this;
    }
    parseInline(text: string, renderer: HtmlRenderer | TextRenderer | null = this.renderer): string {
        if (renderer === null) return "explicit null";
        return renderer.render(text);
    }
    parse(text: string): string {
        return this.parseInline(text, this.textRenderer);
    }
}

const parser = new Parser();
console.log(parser.parse("linked field"), parser.parseInline("default"), parser.parseInline("null", null));

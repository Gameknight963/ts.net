export {};

class HtmlRenderer {
    parser!: Parser;

    render(value: string): string {
        if (value === "image") return this.parser.inline("strong", this.parser.textRenderer);
        return "<" + value + ">";
    }
}

class TextRenderer {
    parser!: Parser;

    render(value: string): string {
        if (value === "strong") return this.parser.inline("inside", this);
        return value;
    }
}

class Parser {
    readonly renderer: HtmlRenderer;
    readonly textRenderer: TextRenderer;

    constructor() {
        this.renderer = new HtmlRenderer();
        this.renderer.parser = this;
        this.textRenderer = new TextRenderer();
        this.textRenderer.parser = this;
    }

    inline(value: string, renderer: HtmlRenderer | TextRenderer = this.renderer): string {
        return renderer.render(value);
    }
}

const parser = new Parser();
console.log(parser.inline("head"), parser.inline("image"));

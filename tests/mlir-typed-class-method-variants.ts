export {};

interface Renderer { render(text: string): string; }

class HtmlRenderer {
    render(text: string): string { return "<p>" + text + "</p>"; }
}

class TextRenderer {
    render(text: string): string { return text; }
}

class QuotedRenderer {
    render(text: string): string { return "[" + text + "]"; }
}

class Parser {
    private renderer = new HtmlRenderer();
    inline(renderer: Renderer = this.renderer): string {
        let result: string = "";
        for (let i: number = 0; i < 3; i++) {
            if (i === 1) continue;
            switch (i) {
                case 0: result += renderer.render("heading"); break;
                default: result += renderer.render("body"); break;
            }
        }
        return result;
    }
}

const parser = new Parser();
const text = new TextRenderer();
const quoted = new QuotedRenderer();
console.log(parser.inline(), parser.inline(text), parser.inline(quoted), parser.inline(undefined));

export {};

interface Renderer { render(text: string): string; }
class HtmlRenderer {
    render(text: string): string { return "<p>" + text + "</p>"; }
}
class TextRenderer {
    render(text: string): string { return text; }
}
class Parser {
    private renderer = new HtmlRenderer();
    inline(text: string, renderer: Renderer = this.renderer): string { return renderer.render(text); }
}

const parser = new Parser();
const text = new TextRenderer();
console.log(parser.inline("original"));
parser.inline = (word: string, renderer?: Renderer): string => "replacement " + (renderer?.render(word) ?? word);
console.log(parser.inline("caption", text));

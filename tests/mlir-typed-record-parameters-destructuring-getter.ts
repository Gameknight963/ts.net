export {};

type Token = { text: string };
class TextRenderer {
    render({ text }: Token, label: string): string { return label + text; }
}

function label(): string { console.log("argument"); return "item:"; }
const token: Token = {
    get text(): string { console.log("getter"); return "word"; },
};
const renderer = new TextRenderer();
console.log(renderer.render(token, label()));

export {};

class Renderer {
    add(amount: number): number { return amount; }
}

class Parser {
    private renderer = new Renderer();
    parse(amount: number, renderer: Renderer = this.renderer): number { return renderer.add(amount); }
}

const parser = new Parser();
console.log(parser.parse(5));
try { console.log(parser.parse(7, null as unknown as Renderer)); }
catch { console.log("null receiver"); }

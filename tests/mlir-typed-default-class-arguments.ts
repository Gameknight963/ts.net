export {};

class Renderer {
    total: number = 0;
    add(amount: number): number { return this.total += amount; }
}

class Parser {
    private renderer = new Renderer();
    parse(amount: number, renderer: Renderer = this.renderer, extra?: number): number {
        return renderer.add(amount + (extra ?? 0));
    }
}

function argument(label: string, result: number): number {
    console.log(label);
    return result;
}

const parser = new Parser();
const external = new Renderer();
console.log(parser.parse(3), parser.parse(7, external), parser.parse(2), external.total);
console.log(parser.parse(argument("first", 4), void argument("default", 0), argument("last", 6)));

class Tokenizer {
    lexer!: Lexer;
    scan(amount: number, lexer: Lexer = this.lexer, extra?: number): number {
        return lexer.add(amount + (extra ?? 0));
    }
}

class Lexer {
    readonly tokenizer = new Tokenizer();
    total: number = 0;
    constructor() { this.tokenizer.lexer = this; }
    add(amount: number): number { return this.total += amount; }
}

const first = new Lexer();
const second = new Lexer();
function redirect(): number {
    first.tokenizer.lexer = second;
    return 6;
}
console.log(first.tokenizer.scan(4, undefined, redirect()));
console.log(first.total, second.total);

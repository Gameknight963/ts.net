export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^a/g, url: disabled };
const gfm = { ...normal, tag: /^b/g, url: /^https:/ };
const pedantic = { ...normal, tag: /^c/g, fences: disabled };
type Rules = { main: typeof normal };

class Tokenizer {
    rules!: Rules;

    scan(text: string): boolean { return this.rules.main.tag.test(argument(text)); }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(useGfm: boolean, usePedantic: boolean = false) {
        const rules: Rules = { main: normal };
        if (useGfm) rules.main = gfm;
        if (usePedantic) rules.main = pedantic;
        this.tokenizer.rules = rules;
    }

    scan(text: string): boolean { return this.tokenizer.scan(text); }
}

function argument(text: string): string {
    console.log("argument", text);
    return text;
}

try { console.log(new Tokenizer().scan("uninitialized")); }
catch { console.log("rules not initialized"); }

const first = new Lexer(false);
const second = new Lexer(false);
const separate = new Lexer(true);
const strict = new Lexer(true, true);
console.log(first.scan("a"), second.scan("a"), separate.scan("b"));
console.log(strict.scan("c"), strict.scan("c"), strict.scan("c"));
console.log(normal.tag.lastIndex, gfm.tag.lastIndex, pedantic.tag.lastIndex);

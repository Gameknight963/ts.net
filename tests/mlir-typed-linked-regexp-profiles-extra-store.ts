export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^a/, url: disabled };
const gfm = { ...normal, tag: /^b/, url: /^https:/ };
type Rules = { main: typeof normal; label?: string };

class Tokenizer {
    rules!: Rules;
    scan(text: string): boolean { return this.rules.main.tag.test(text); }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(useGfm: boolean) {
        const rules: Rules = { main: normal };
        if (useGfm) rules.main = gfm;
        this.tokenizer.rules = rules;
        if (useGfm) this.tokenizer.rules = { main: normal, label: "reset" };
    }

    scan(text: string): boolean { return this.tokenizer.scan(text); }
}

console.log(new Lexer(true).scan("a"), new Lexer(false).scan("b"));

export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^a/, url: disabled };
const gfm = { ...normal, tag: /^b/, url: /^https:/ };
type Rules = { main: typeof normal };

class Tokenizer {
    rules!: Rules;
    getRules(): Rules { return this.rules; }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(useGfm: boolean) {
        const rules: Rules = { main: normal };
        if (useGfm) rules.main = gfm;
        this.tokenizer.rules = rules;
    }

    getRules(): Rules { return this.tokenizer.getRules(); }
}

console.log(new Lexer(true).getRules().main.tag.test("b"));

const rules = { word: /a/ };

class Lexer {
    private text: string;
    constructor(text: string) { this.text = text; }

    static lex(text: string): boolean {
        return new Lexer(text).lex();
    }

    lex(): boolean { return rules.word.test(this.text); }
}

function beforeAlias(): boolean {
    return lex(argument());
}

function argument(): string {
    console.log("argument evaluated before alias initialization");
    return "a";
}

try {
    beforeAlias();
} catch {
    console.log("alias not initialized");
}

const lex = Lexer.lex;
export { lex };

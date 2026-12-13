export {};

const rules = { word: /a/ };

class Lexer {
    private text: string;

    constructor(text: string) {
        console.log("construct", text);
        this.text = text;
    }

    static lex(text: string): boolean {
        const lexer = new Lexer(text);
        return lexer.lex();
    }

    lex(): boolean {
        return rules.word.test(this.text);
    }
}

console.log(Lexer.lex("a"), Lexer.lex("b"));

export {};

class Lexer {
    static lex(text: string): boolean {
        const Constructor = Lexer;
        return new Constructor().lex(text);
    }

    lex(text: string): boolean {
        return text === "a";
    }
}

console.log(Lexer.lex("a"), Lexer.lex("b"));

export {};

class Lexer {
    static lex(text: string): boolean { return text === "a"; }
}

const lex = Lexer.lex;
Lexer.lex = (text: string): boolean => text === "b";
console.log(lex("a"), Lexer.lex("a"), Lexer.lex("b"));

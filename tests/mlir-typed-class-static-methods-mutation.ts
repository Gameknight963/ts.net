export {};

class Rules {
    static check(text: string): boolean { return text === "a"; }
}

console.log(Rules.check("a"));
Rules.check = (text: string): boolean => text === "b";
console.log(Rules.check("a"), Rules.check("b"));

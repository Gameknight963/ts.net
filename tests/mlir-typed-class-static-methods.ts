export {};

const block = { word: /a/ };
const inline = { word: /b/ };

function argument(): string {
    console.log("argument");
    return "a";
}

try {
    // @ts-expect-error Exercise a call before the class is initialized.
    Rules.check(argument());
} catch {
    console.log("class not initialized");
}

class Rules {
    static get rules() { return { block, inline }; }
    static check(text: string): boolean { return block.word.test(text); }
    check(text: string): boolean { return inline.word.test(text); }
}

const instance = new Rules();
console.log(Rules.rules.block.word.test("a"), Rules.check(argument()), instance.check("b"));

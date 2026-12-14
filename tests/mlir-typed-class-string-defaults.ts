export {};

class Punctuation {
    test(maskedSrc: string, runStart: number, replace: boolean, prevChar = ""): boolean {
        const runPrevChar = [...maskedSrc.slice(Math.max(0, runStart - 2), runStart)].at(-1) ?? "";
        if (replace) prevChar = runPrevChar;
        return /[!*]/.test(prevChar);
    }
}

const rules = { word: /[\p{L}\p{N}]/u };
class WordChecker {
    contains(replace: boolean, value = ""): boolean {
        if (replace) value = "É";
        return !!value.match(rules.word);
    }
}

const checker = new Punctuation();
console.log(checker.test("a!", 2, true), checker.test("a!", 2, false));
console.log(checker.test("a!", 2, false, "*"), checker.test("ab", 2, true, "*"));
console.log(checker.test("a!", 2, false, void console.log("argument")));
const word = new WordChecker();
console.log(word.contains(false), word.contains(true), word.contains(false, "7"), word.contains(false, "!"));

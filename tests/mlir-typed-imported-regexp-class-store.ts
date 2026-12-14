import { other } from "./mlir-typed-imported-regexp-rules";

type Token = { type: string; raw: string };
type Rules = { other: { anyLine: RegExp; cached: (index: number) => RegExp } };

class Tokenizer {
    rules!: Rules;

    hasMultipleLines(raw: string): boolean {
        const tokens: Token[] = [{ type: "text", raw: "ignored" }, { type: "space", raw }];
        const spaces = tokens.filter(token => token.type === "space");
        return spaces.length > 0 && spaces.some(token => this.rules.other.anyLine.test(token.raw));
    }

    testCached(raw: string): boolean {
        return this.rules.other.cached(1).test(raw);
    }

}

const tokenizer = new Tokenizer();
tokenizer.rules = { other };
console.log(tokenizer.hasMultipleLines("\n\n"), tokenizer.hasMultipleLines(" "));
console.log(tokenizer.testCached("aa"), tokenizer.testCached("aa"));

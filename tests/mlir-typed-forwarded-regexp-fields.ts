export {};

const patterns = { word: /a/g };
type Rules = { other: { word: RegExp } };
type Token = { type: string; raw: string };

class Tokenizer {
    rules!: Rules;

    scan(raw: string): boolean {
        const rows: Token[] = [{ type: "space", raw }];
        const active = rows.filter(row => row.type === "space");
        return active.some(row => this.rules.other.word.test(row.raw));
    }
}

const tokenizer = new Tokenizer();
try { console.log(tokenizer.scan("a")); }
catch { console.log("rules not initialized"); }
tokenizer.rules = { other: { word: patterns.word } };
console.log(tokenizer.scan("a"), patterns.word.lastIndex);
console.log(tokenizer.scan("a"), patterns.word.lastIndex);
patterns.word.lastIndex = 1;
console.log(tokenizer.scan("ba"), patterns.word.lastIndex);

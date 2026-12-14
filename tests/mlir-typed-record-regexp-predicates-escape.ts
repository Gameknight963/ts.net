export {};

class Tokenizer {
    rules!: { pattern: RegExp };

    scan(): boolean {
        const rows = [{ raw: "a" }];
        return rows.some(row => this.rules.pattern.test(row.raw));
    }

    later(): () => boolean { return () => this.rules.pattern.test("b"); }
}

const tokenizer = new Tokenizer();
tokenizer.rules = { pattern: /a/ };
const check = tokenizer.later();
console.log(tokenizer.scan(), check());
tokenizer.rules = { pattern: /b/ };
console.log(check());

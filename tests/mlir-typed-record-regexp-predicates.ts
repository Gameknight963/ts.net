export {};

type Rules = { main: { pattern: RegExp } };
type Token = { raw: string; active: boolean };
const rules = { pattern: /a/ };

function scanModule(): boolean {
    const rows: Token[] = [{ raw: "b", active: false }, { raw: "a", active: true }];
    return rows.some(row => rules.pattern.test(row.raw));
}

class Tokenizer {
    rules!: Rules;

    scan(): boolean {
        const rows: Token[] = [{ raw: "skip", active: false }, { raw: "a", active: true }, { raw: "ba", active: true }];
        const selected = rows.filter(row => row.active);
        return selected.some(row => this.rules.main.pattern.test(row.raw));
    }

    index(): number { return this.rules.main.pattern.lastIndex; }
}

const tokenizer = new Tokenizer();
tokenizer.rules = { main: { pattern: /a/g } };
console.log(scanModule());
console.log(tokenizer.scan(), tokenizer.index(), tokenizer.scan(), tokenizer.index());

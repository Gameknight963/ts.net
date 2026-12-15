type Rules = { other: { anyLine: RegExp } };

class Scanner {
    rules!: Rules;

    constructor() {
        this.rules = { other: { anyLine: /x/g } };
    }

    matches(text: string): boolean {
        return this.rules.other.anyLine.test(text);
    }

    lastIndex(): number {
        return this.rules.other.anyLine.lastIndex;
    }
}

const first = new Scanner();
const second = new Scanner();
console.log(first.lastIndex(), second.lastIndex());
console.log(first.matches("x"), first.lastIndex(), second.lastIndex());
console.log(first.matches("x"), first.lastIndex(), second.lastIndex());
console.log(second.matches("x"), first.lastIndex(), second.lastIndex());

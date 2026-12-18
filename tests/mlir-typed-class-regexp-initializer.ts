export {};

class Scanner {
    rules = { other: { anyLine: /\n.*\n/g } };
    hasLineGap(raw: string): boolean { return this.rules.other.anyLine.test(raw); }
    position(): number { return this.rules.other.anyLine.lastIndex; }
}

const first = new Scanner();
const second = new Scanner();
console.log(first.hasLineGap('a\n\nb'), first.position());
console.log(first.hasLineGap('a\n\nb'), first.position());
console.log(second.hasLineGap('a\n\nb'), second.position());

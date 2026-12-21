export {};

const other = { threshold: 1 };

class Scanner {
  rules = { other };

  read(): number {
    return this.rules.other.threshold;
  }
}

const scanner = new Scanner();
console.log(scanner.read());

const lineRules = { anyLine: /\n.+\n/ };

class RegexScanner {
  rules = { lineRules };

  hasMultiple(raw: string): boolean {
    return this.rules.lineRules.anyLine.test(raw);
  }
}

console.log(new RegexScanner().hasMultiple("\na\n"));

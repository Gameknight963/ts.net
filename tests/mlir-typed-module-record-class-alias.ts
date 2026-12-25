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

const opaque: any = null;
type PlainLineRules = { anyLine: RegExp; opaque: any; kind: 'plain' };
type ExtendedLineRules = { anyLine: RegExp; opaque: any; kind: 'extended' };
const lineRules: PlainLineRules | ExtendedLineRules = { anyLine: /\n.+\n/, opaque, kind: 'plain' };

class RegexScanner {
  rules = { lineRules };

  hasMultiple(raw: string): boolean {
    return this.rules.lineRules.anyLine.test(raw);
  }
}

console.log(new RegexScanner().hasMultiple("\na\n"));

type Rules = { other: { anyLine: RegExp } };
type Token = { type: 'space' | 'text'; raw: string };

class Scanner {
    rules!: Rules;

    constructor(rules: Rules) {
        this.rules = rules;
    }

    hasMatchingSpace(tokens: Token[]): boolean {
        const spaces = tokens.filter((token: Token): boolean => token.type === 'space');
        return spaces.length > 0 && spaces.some((token: Token): boolean => this.rules.other.anyLine.test(token.raw));
    }
}

const sharedRules: Rules = { other: { anyLine: /x/ } };
const first = new Scanner(sharedRules);
const second = new Scanner({ other: { anyLine: /y/ } });
const tokens: Token[] = [{ type: 'space', raw: 'x' }, { type: 'text', raw: 'y' }];
console.log(first.hasMatchingSpace(tokens), second.hasMatchingSpace(tokens));
sharedRules.other.anyLine = /y/;
console.log(first.hasMatchingSpace(tokens), second.hasMatchingSpace(tokens));

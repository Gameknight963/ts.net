type Token = { type: 'space'; raw: string } | { type: 'text'; raw: string; text: string };
type Rules = { other: { anyLine: RegExp } };

class Tokenizer {
    rules: Rules;

    constructor(rules: Rules) {
        this.rules = rules;
    }

    hasMultipleLines(tokens: Token[]): boolean {
        const spacers = tokens.filter((token: Token): boolean => token.type === 'space');
        return spacers.length > 0 && spacers.some((token: Token): boolean =>
            this.rules.other.anyLine.test(token.raw));
    }
}

const first = new Tokenizer({ other: { anyLine: /\n.*\n/g } });
const second = new Tokenizer({ other: { anyLine: /\n.*\n/g } });
const tokens: Token[] = [{ type: 'space', raw: '\n\n' }, { type: 'text', raw: 'plain', text: 'plain' }];
console.log(first.hasMultipleLines(tokens), first.hasMultipleLines(tokens), second.hasMultipleLines(tokens));

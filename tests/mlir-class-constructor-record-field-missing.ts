type Rules = { other: { anyLine: RegExp } };

class Scanner {
    rules!: Rules;

    constructor(initialize: boolean) {
        if (initialize) this.rules = { other: { anyLine: /x/g } };
    }

    matches(text: string): boolean {
        return this.rules.other.anyLine.test(text);
    }
}

try {
    console.log(new Scanner(false).matches("x"));
} catch (error) {
    console.log(error instanceof TypeError);
}

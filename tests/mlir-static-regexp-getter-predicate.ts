type Rules = { regex: RegExp };

class RuleProvider {
    static get rules(): Rules {
        return { regex: /a/g };
    }
}

function matches(value: string): boolean {
    return RuleProvider.rules.regex.test(value);
}

console.log(matches("a"), matches("a"));

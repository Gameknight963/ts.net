export {};

type Group = { pattern: RegExp };
type Rules = { main: Group };

const profiles = {
    basic: { pattern: /a/g },
    strict: { pattern: /^b/ },
};

function text(): string {
    console.log("test argument");
    return "a";
}

class Tokenizer {
    rules!: Rules;
    scan(): boolean { return this.rules.main.pattern.test(text()); }
    index(): number { return this.rules.main.pattern.lastIndex; }
    reset(): void { this.rules.main.pattern.lastIndex = 0; }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(strict: boolean) {
        const rules: Rules = { main: profiles.basic };
        if (strict) rules.main = profiles.strict;
        this.tokenizer.rules = rules;
    }

    scan(): boolean { return this.tokenizer.scan(); }
    index(): number { return this.tokenizer.index(); }
    reset(): void { this.tokenizer.reset(); }
}

try { console.log(new Tokenizer().scan()); }
catch { console.log("rules not initialized"); }

const first = new Lexer(false);
const second = new Lexer(false);
const strict = new Lexer(true);
console.log(first.scan(), second.index(), strict.index());
console.log(second.scan(), first.index(), strict.scan());
console.log(first.scan(), second.index());
second.reset();
console.log(first.index(), first.scan());

type RootRules = { block: { newline: RegExp } };

class RootTokenizer {
    rules!: RootRules;
    unusedState!: { text: string };
    space(input: string): boolean { return this.rules.block.newline.test(input); }
    unusedRootText(): string { return this.unusedState.text; }
}

const initialized = new RootTokenizer();
const uninitialized = new RootTokenizer();
try { initialized.space("\n"); }
catch { console.log("before rule assignment"); }
initialized.rules = { block: { newline: /^\n/ } };
console.log(initialized.space("text"), initialized.space("\n"));
console.log(initialized.rules.block.newline.test("\n"));
try { uninitialized.space("\n"); }
catch { console.log("other instance has no rules"); }
uninitialized.rules = { block: { newline: /^text/ } } as RootRules;
console.log(uninitialized.space("text"), initialized.space("text"));

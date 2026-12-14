export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^a/, url: disabled };
const gfm = { ...normal, tag: /^b/, url: /^https:/ };
const original = { mark: /^original/ };
const backup = { mark: /^backup/ };
type Rules = { main: typeof normal; extra: typeof original };

function inspect(rules: Rules, text: string): void {
    console.log("inspect");
    console.log(rules.main.tag.test(text), rules.extra.mark.source);
}

function forward(rules: Rules, text: string): void {
    const alias = rules;
    console.log("forward");
    inspect(alias, text);
}

function ignore(_rules: Rules, text: string): void {
    console.log("ignored", text);
}

function present(rules: Rules): boolean { return !!rules; }

function replacement(): typeof original {
    console.log("replacement");
    return backup;
}

function replace(rules: Rules): void { rules.extra = replacement(); }

class Tokenizer {
    rules!: Rules;
    scan(text: string): void { forward(this.rules, argument(text)); }
    ignore(text: string): void { ignore(this.rules, argument(text)); }
    replace(): void { replace(this.rules); }
    present(): boolean { return present(this.rules); }
}

class Lexer {
    private tokenizer = new Tokenizer();

    constructor(useGfm: boolean) {
        const rules: Rules = { main: normal, extra: original };
        if (useGfm) rules.main = gfm;
        inspect(rules, useGfm ? "b" : "a");
        this.tokenizer.rules = rules;
    }

    scan(text: string): void { this.tokenizer.scan(text); }
    replace(): void { this.tokenizer.replace(); }
    present(): boolean { return this.tokenizer.present(); }
}

function argument(text: string): string {
    console.log("argument", text);
    return text;
}

const empty = new Tokenizer();
console.log(empty.present());
empty.ignore("unused");
try { empty.scan("uninitialized"); }
catch { console.log("read before setup"); }
try { empty.replace(); }
catch { console.log("write before setup"); }

const lexer = new Lexer(true);
console.log(lexer.present());
lexer.replace();
lexer.scan("b");

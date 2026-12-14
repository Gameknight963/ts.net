export {};

class Tokenizer<Context> {
    lexer!: Lexer;
    private unusedSettings!: { message: string };
    scan(bytes: number): number {
        const live = () => bytes;
        return forward(this.lexer, observe(live()));
    }
    dormantDiagnostic(depth: number): string {
        return depth > 0 ? this.dormantDiagnostic(depth - 1) : this.#diagnosticMessage(depth);
    }
    #diagnosticMessage(depth: number): string {
        while (depth > 0) {
            const unusedRead = () => diagnosticText(this.dormantDiagnostic(0), depth);
            if (depth === 1) break;
            return unusedRead();
        }
        return this.unusedSettings.message;
    }
}

class Lexer {
    readonly tokenizer: Tokenizer<Lexer>;
    total: number = 0;
    constructor() {
        this.tokenizer = new Tokenizer<Lexer>();
        this.tokenizer.lexer = this;
    }
    static get rules(): { tag: RegExp } {
        console.log("unused getter ran");
        return { tag: /^hidden/ };
    }
    bump(bytes: number): number { return this.total += bytes; }
    lex(bytes: number): number { return this.tokenizer.scan(bytes); }
}

function diagnosticText(value: string, depth: number): string {
    if (depth > 0) return diagnosticContinuation(value, depth - 1);
    const lookup = { current: () => value };
    return Reflect.get(lookup, "current")();
}
function diagnosticContinuation(value: string, depth: number): string {
    return diagnosticText(value, depth);
}

function observe(bytes: number): number {
    console.log("argument", bytes);
    return bytes;
}
function forward(lexer: Lexer, bytes: number): number { return emit(lexer, bytes); }
function emit(lexer: Lexer, bytes: number): number { return lexer.bump(bytes); }

const first = new Lexer();
const second = new Lexer();
console.log(first.lex(3), second.lex(1), first.tokenizer.scan(5), first.total, second.total);
first.tokenizer.lexer = second;
console.log(first.lex(2), first.total, second.total);
try { new Tokenizer<number>().scan(7); }
catch { console.log("unset link"); }

console.log("a|b".replace(/\|/g, (match, offset, input) => {
    let index = offset;
    return --index >= 0 && input[index] === "a" ? ":" : match;
}));

const unrelated = { diagnosticMessage: "unrelated record" };
console.log(unrelated.diagnosticMessage.toUpperCase());

class LiveDiagnostics {
    #diagnosticMessage(value: number): number { return value * 2; }
    report(value: number): number { return this.#diagnosticMessage(value); }
}
console.log(new LiveDiagnostics().report(4));

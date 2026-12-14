export {};

type Token = { type: string; raw: string };
type State = { top: boolean; lastToken?: Token };

function observe(field: string, value: string): string {
    console.log(field, value);
    return value;
}

class Lexer {
    private state: State;
    private tokens: Token[];

    constructor() {
        this.tokens = [];
        this.state = { top: true };
    }

    push(type: string, raw: string): void {
        this.append(this.tokens, type, raw);
    }

    private append(tokens: Token[], type: string, raw: string): void {
        const destination = tokens;
        if (type === "heading") {
            const row = { type: observe("type", type), raw: observe("raw", raw) };
            destination.push(row as Token);
        } else {
            destination.push({ type: observe("type", type), raw: observe("raw", raw) } as Token);
        }
        this.state.lastToken = destination.at(-1);
    }

    describe(): string {
        const prior = this.state.lastToken;
        return prior ? prior.type + ":" + prior.raw : "empty";
    }

    rename(): void {
        const prior = this.state.lastToken;
        if (prior) prior.raw = "renamed";
    }

    kind(): string { return this.state.lastToken?.type ?? "empty"; }
    remember(index: number): void { this.state.lastToken = this.tokens[index]; }
    clear(): void { this.state.lastToken = undefined; }
    lastRaw(): string { return this.tokens.at(-1)?.raw ?? "empty"; }

    save(note: string, tokens: Token[] = []): void {
        if (note) {
            tokens.push({ type: note, raw: note });
            console.log("fresh size", tokens.length);
        }
        const forwarded = tokens;
        this.relay(forwarded);
    }

    private relay(tokens: Token[]): void {
        this.state.lastToken = tokens.at(-1);
    }

    useDefault(): void { this.save(""); }
    useFresh(note: string): void { this.save(note, []); }

    useLocal(first: string, second: string): void {
        const local: Token[] = [];
        let pass: number = 0;
        while (pass < 2) {
            if (pass++ === 0) {
                this.save(first, local);
                continue;
            }
            this.save(second, local);
            break;
        }
        console.log("local size", local.length);
        this.state.lastToken = local.at(0);
    }

    replaceThenRestore(): void {
        const saved = this.state.lastToken;
        this.save("", this.tokens);
        console.log("temporary", this.kind());
        this.state.lastToken = saved;
    }
}

const lexer = new Lexer();
console.log(lexer.describe(), lexer.kind(), lexer.lastRaw());
lexer.push("heading", "# heading");
console.log(lexer.describe());
lexer.rename();
console.log(lexer.lastRaw());
lexer.clear();
lexer.replaceThenRestore();
console.log(lexer.describe(), lexer.lastRaw(), lexer.kind());
lexer.push("text", "a paragraph");
lexer.remember(0);
lexer.replaceThenRestore();
console.log(lexer.describe(), lexer.lastRaw(), lexer.kind());
lexer.remember(123);
console.log(lexer.describe(), lexer.kind());
lexer.remember(0);
lexer.useDefault();
console.log(lexer.describe(), lexer.lastRaw());
lexer.useFresh("first fresh list");
console.log(lexer.describe(), lexer.lastRaw());
lexer.useFresh("second fresh list");
console.log(lexer.describe(), lexer.lastRaw());
lexer.useLocal("first local", "second local");
console.log(lexer.describe(), lexer.lastRaw());

class Tokenizer {
    private lexer = new Lexer();

    collect(first: string, second: string): string {
        const local: Token[] = [];
        this.lexer.push("heading", "owned");
        this.lexer.save(first, local);
        this.lexer.save(second, local);
        console.log("foreign local size", local.length, local.at(0)?.raw ?? "empty");
        return this.lexer.describe();
    }
}

const tokenizer = new Tokenizer();
console.log(tokenizer.collect("first foreign row", "second foreign row"));
console.log(tokenizer.collect("another first row", "another second row"));

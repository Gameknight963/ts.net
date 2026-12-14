export {};

type Token = { type: string; depth: number; escaped: boolean };

function missingType(): string {
    console.log("missing type");
    return "empty";
}

function lastIndex(): number {
    console.log("index evaluated");
    return -1;
}

class Tokens {
    private tokens: Token[];

    constructor() { this.tokens = []; }

    add(type: string, depth: number, escaped: boolean): void {
        this.tokens.push({ type, depth, escaped });
    }

    describe(): string {
        const last = this.tokens.at(-1);
        return (last?.type ?? missingType()) + ":" + (last?.depth ?? -1) + ":" + (last?.escaped ?? true);
    }

    lastType(): string {
        return this.tokens.at(lastIndex())?.type ?? missingType();
    }
}

const tokens = new Tokens();
console.log(tokens.describe(), tokens.lastType());
tokens.add("", 0, false);
console.log(tokens.describe(), tokens.lastType());
tokens.add("heading", 2, true);
console.log(tokens.describe(), tokens.lastType());

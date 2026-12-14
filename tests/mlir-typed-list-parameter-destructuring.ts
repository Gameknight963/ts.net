export {};

type Token = { text: string };

class Renderer<Output = string> {
    render({ text }: Token, prefix: number): Output {
        if (prefix === 0) return text as Output;
        return ("[" + text + "]") as Output;
    }
}

function missingIndex(): number {
    console.log("index");
    return 2;
}

function prefix(): number {
    console.log("later argument");
    return 1;
}

function describe({ text }: Token, count: number = prefix()): string {
    return text + ":" + count;
}

const renderer = new Renderer();
const tokens: Token[] = [{ text: "one" }, { text: "two" }];
console.log(renderer.render(tokens[0], 0));
for (const token of tokens) console.log(renderer.render(token, 1));
for (let i = 0; i < tokens.length; i++) console.log(describe(tokens[i]));

try {
    renderer.render(tokens[missingIndex()], prefix());
} catch {
    console.log("missing before method body");
}

try {
    describe(tokens[missingIndex()]);
} catch {
    console.log("missing before default");
}

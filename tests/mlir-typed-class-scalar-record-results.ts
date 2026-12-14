export {};

type Token = { text: string };
type MaybeToken = { text?: string };

class Renderer<Output = string> {
    destructure({ text }: Token): Output { return text as Output; }
    field(token: Token): Output { return token.text as Output; }
    maybe(token: MaybeToken): Output { return token.text as Output; }
}

const renderer = new Renderer();
console.log(renderer.destructure({ text: "one" }), renderer.field({ text: "two" }));
console.log(renderer.maybe({ text: "" }) === "", renderer.maybe({ text: "three" }));
console.log(renderer.maybe({}) === undefined);

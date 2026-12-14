export {};

type Token = { text: string; lang?: string };

function render({ text, lang }: Token): string {
    return text + ":" + (lang || "-");
}

Object.defineProperty(Object.prototype, "lang", { value: "inherited", configurable: true });
try {
    console.log(render({ text: "one" }), render({ text: "two", lang: "own" }));
} finally {
    delete (Object.prototype as Token).lang;
}

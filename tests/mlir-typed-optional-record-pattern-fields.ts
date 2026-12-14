export {};

type Token = { text: string; lang?: string; escaped?: boolean; depth?: number; silent?: boolean };

class Renderer {
    render({ text, lang, escaped, depth, silent }: Token): string {
        console.log(lang === undefined, escaped === undefined, depth === undefined, silent === undefined);
        return text + ":" + (lang || "-") + ":" + (escaped ? "escaped" : "raw") + ":" + (depth ?? -1);
    }
}

const renderer = new Renderer();
console.log(renderer.render({ text: "present", lang: "ts", escaped: true, depth: 1 }));
console.log(renderer.render({ text: "falsy", lang: "", escaped: false, depth: 0 }));
console.log(renderer.render({ text: "missing" }));
console.log(renderer.render({ text: "undefined", lang: undefined, escaped: undefined, depth: undefined }));

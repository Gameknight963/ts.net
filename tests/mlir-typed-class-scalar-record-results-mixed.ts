export {};

class Renderer<Output = string | number> {
    render({ text }: { text: string }, keepText: boolean): Output {
        if (keepText) return text as Output;
        return 7 as Output;
    }
}

const renderer = new Renderer();
console.log(renderer.render({ text: "one" }, true), renderer.render({ text: "two" }, false));

export {};

class Renderer<Output = string | number> {
    render(token: { text?: string }): Output {
        return ((token.text as string) + 2) as Output;
    }
}

const renderer = new Renderer();
console.log(renderer.render({ text: "" }), renderer.render({}));

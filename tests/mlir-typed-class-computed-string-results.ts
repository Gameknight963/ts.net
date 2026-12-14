export {};

function mark(value: number): number {
    console.log("value", value);
    return value;
}

class Renderer<Output = string> {
    render(flag: boolean, value: number): Output {
        return (flag ? "prefix" + (flag ? "!" : "?") + mark(value) : `${mark(value)}:suffix`) as Output;
    }

    missing(token: { text?: string }): Output {
        return ("text=" + token.text) as Output;
    }
}

const renderer = new Renderer();
console.log(renderer.render(true, 1));
console.log(renderer.render(false, 2));
console.log(renderer.missing({ text: "" }), renderer.missing({}));

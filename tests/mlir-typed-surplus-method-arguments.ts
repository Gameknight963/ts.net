export {};

function argument(text: string): string {
    console.log(text);
    if (text === "throwing") throw new Error(text);
    return text;
}

class Renderer {
    run(text: string): string {
        console.log("run");
        return text;
    }
    br(): string {
        console.log("br");
        return "line";
    }
}

const renderer: { run(text: string, extra: string): string; br(extra: string): string } = new Renderer();
console.log(renderer.run(argument("used"), argument("discarded")));
console.log(renderer.br(argument("line argument")));
try {
    renderer.br(argument("throwing"));
} catch {
    console.log("caught");
}

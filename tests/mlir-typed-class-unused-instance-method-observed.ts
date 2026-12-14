export {};

class Renderer<Output = string> {
    private settings!: { prefix: string };

    decorate({ text }: { text: string }): Output {
        return (this.settings.prefix + text) as Output;
    }

    lineBreak(): Output { return "\n" as Output; }
}

const renderer = new Renderer();
console.log(Object.hasOwn(renderer, "settings"));
console.log(typeof Reflect.get(renderer, "decorate"));
console.log(JSON.stringify(renderer.lineBreak()));

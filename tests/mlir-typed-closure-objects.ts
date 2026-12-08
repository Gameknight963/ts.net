export {};

function edit(initial: string, suffix: string) {
    let source: string = initial;
    const editor = {
        append(text: string) {
            source += text;
            return editor;
        },
        read: (): string => source + suffix,
    };
    return editor;
}

function reverse(initial: string, suffix: string) {
    let source: string = initial;
    const editor = {
        append: (text: string) => {
            source = text + source;
            return editor;
        },
        read(): string { return suffix + source; },
    };
    return editor;
}

function work(): boolean {
    const first = edit("a", "!");
    const second = edit("b", "?");
    const alias = first.append("x");
    console.log(alias === first);
    console.log(alias.read());
    first.append("y").append("z");
    console.log(alias.read());
    console.log(second.read());
    return first !== second;
}

function argument(value: string): string {
    console.log(value);
    return value;
}

console.log(work());
const shared = reverse(argument("a"), argument("!"));
console.log(shared.append(argument("x")).append(argument("y")).read());

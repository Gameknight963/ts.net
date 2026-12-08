export {};

function edit(initial: string, suffix: string = "?") {
    let source: string = initial;
    const editor = {
        append(text: string = "z") {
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
    const second = edit("b");
    const alias = first.append("x");
    console.log(alias === first);
    console.log(alias.read());
    first.append("y").append();
    console.log(alias.read());
    console.log(second.read());
    return first !== second;
}

function argument(value: string): string {
    console.log(value);
    return value;
}

function label(value: string = argument("!start")): string {
    return value.slice(1);
}

function count(initial: number = 2) {
    let value: number = initial;
    const counter = {
        add(amount: number = 1) {
            value += amount;
            return counter;
        },
        read(): number { return value; },
    };
    return counter;
}

console.log(work());
const shared = reverse(argument("a"), argument("!"));
console.log(shared.append(argument("x")).append(argument("y")).read());
console.log(count().add().add(3).read());
console.log(label(), label(undefined), label("!end"));
console.log(label(void argument("side effect")));

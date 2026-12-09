export {};

function edit(initial: string) {
    let source: string = initial;
    const editor = {
        append(text: string) {
            source += text;
            return editor;
        },
        read(): string { return source; },
    };
    return editor;
}

const editor = edit("a");
const detached = editor.read;
editor.append("b");
editor.read = (): string => "replacement";
console.log(detached(), editor.read());

const makeCounter = (initial: number) => {
    let count: number = initial;
    return {
        add(amount: number): void { count += amount; },
        read(): number { return count; },
    };
};
const counter = makeCounter(3);
const readCount = counter.read;
counter.add(4);
counter.read = (): number => 100;
console.log(readCount(), counter.read());

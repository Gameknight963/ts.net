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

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

const makeByteCounter = () => {
    let count: number = 1;
    return {
        add(bytes: Uint8Array): void { count += bytes[0]; },
        read(): number { return count; },
    };
};
const byteCounter = makeByteCounter();
byteCounter.add(new Uint8Array([2]));
byteCounter.add(new Uint16Array([500]) as unknown as Uint8Array);
console.log(byteCounter.read());

function namedCounter(value: number) {
    function add(amount: number): void { value += amount; }
    function read(): number { return value; }
    add(2);
    return { add, read };
}

const named = namedCounter(5);
const readNamed = named.read;
named.add(3);
console.log(readNamed());

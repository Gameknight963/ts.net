export {};

function read(): string {
    const words: string[] = ["ordinary"];
    words[Symbol.iterator] = function* (): Generator<string, undefined, unknown> {
        yield "custom";
        return undefined;
    };
    for (const word of words) return word;
    return "empty";
}

console.log(read());

export {};

function peek(input: string, index: number): boolean | undefined {
    const words = input.split("|");
    return words[index]?.startsWith("o");
}

console.log(peek("one|two", 0), peek("one|two", 1), peek("one|two", 4));

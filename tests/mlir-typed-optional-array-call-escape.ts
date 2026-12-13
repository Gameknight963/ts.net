export {};

function peek(input: string, index: number): number | undefined {
    const words = input.split("|");
    return words[index]?.localeCompare("one");
}

console.log(peek("one|two", 0), peek("one|two", 1), peek("one|two", 4));

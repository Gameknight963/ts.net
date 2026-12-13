export {};

function match(text: string): string | undefined {
    const result = text.match(/^(a)/);
    return result?.[1];
}

console.log(match("abc"), match("other"));

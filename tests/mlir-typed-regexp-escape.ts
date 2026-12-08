export {};

function match(pattern: RegExp, text: string): boolean {
    return pattern.test(text);
}

const literal = /no/;
console.log(match(literal, "yes"));
const fake = { test: (text: string): boolean => text === "yes" } as unknown as RegExp;
console.log(match(fake, "yes"));
const overridden = /yes/;
overridden.exec = (_text: string): RegExpExecArray | null => null;
console.log(match(overridden, "yes"));

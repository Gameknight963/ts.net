export {};

type Factory = (indent: number) => RegExp;

function apply(factory: Factory, indent: number): RegExp {
    return factory(indent);
}

const real = apply((indent: number): RegExp => new RegExp(`^ {${indent}}#`), 1);
const fake = apply((indent: number): RegExp => ({
    test: (text: string): boolean => text === "ab",
}) as unknown as RegExp, 2);
console.log(real.test(" #"), fake.test("ab"), fake.test("a"));

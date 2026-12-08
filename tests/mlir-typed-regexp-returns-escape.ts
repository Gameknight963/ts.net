export {};

function make(real: boolean): RegExp {
    if (real) return /^title/;
    return { test: (text: string): boolean => text === "fallback" } as unknown as RegExp;
}

console.log(make(true).test("title"));
console.log(make(false).test("fallback"));

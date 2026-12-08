export {};

function describe(pattern: string | RegExp): string {
    return typeof pattern === "string" ? pattern : pattern.source;
}

console.log(describe("literal"));
console.log(describe(/real/));
const fake = { source: "fake" } as unknown as RegExp;
console.log(describe(fake));

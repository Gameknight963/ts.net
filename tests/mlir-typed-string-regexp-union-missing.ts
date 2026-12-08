export {};

function describe(pattern: string | RegExp): string {
    return typeof pattern === "string" ? pattern : pattern.source;
}

console.log(describe("literal"));
console.log(describe(/real/));
const missing: string[] = new Array<string>(1);
try {
    console.log(describe(missing[0]));
} catch {
    console.log("missing");
}

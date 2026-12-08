export {};

function pattern(prefix: string, suffix: number): RegExp {
    return new RegExp(prefix + suffix);
}

function matchesNaN(prefix: string, suffix: number): boolean {
    return new RegExp("NaN").test(prefix + suffix);
}

const prefixes = new Array<string>(2);
prefixes[0] = "^x";
const complete = pattern(prefixes[0], 1);
const missing = pattern(prefixes[1], 1);
console.log(complete.source, missing.source, missing.test("NaN"), matchesNaN(prefixes[1], 1));
try {
    new RegExp("a", prefixes[1] + 1);
} catch {
    console.log("invalid flags");
}

export {};

const normal = { pattern: /a/g };
const absent = { exec: () => null } as unknown as RegExp;
const disabled = { pattern: absent };

function argument(text: string): string {
    console.log("argument", text);
    if (text === "throw") {
        console.log("argument throws");
        throw new Error("argument failed");
    }
    return text;
}

function scan(skip: boolean, guard: boolean, input: string): boolean {
    const rules = { block: normal };
    if (skip) rules.block = disabled;
    return (!guard || !skip) && rules.block.pattern.test(argument(input));
}

console.log(scan(false, true, "a"));
console.log(scan(true, true, "a"));
console.log(scan(false, true, "a"));
try {
    console.log(scan(true, false, "a"));
} catch {
    console.log("missing test");
}
try {
    console.log(scan(true, false, "throw"));
} catch {
    console.log("caught argument");
}

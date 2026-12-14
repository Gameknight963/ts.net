export {};

const rules = { start: /^x/g };

function rewrite(options: typeof rules, input: string): () => boolean {
    const mapped = input.split(",").map((line: string): string =>
        options.start.test(line) ? line : "");
    console.log(mapped.join("|"));
    return () => options.start.test("x");
}

const test = rewrite(rules, "x1,x2,x3");
console.log(test(), test());

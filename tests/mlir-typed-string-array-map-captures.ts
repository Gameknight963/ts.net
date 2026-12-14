export {};

const rules = { start: /^x/g };

function rewrite(options: typeof rules, input: string): string {
    const prefix: string = "ok:";
    const first = input.split(",").map((line: string): string =>
        options.start.test(line) ? prefix + line : "");
    const second = "x".split("").map((line: string): string =>
        options.start.test(line) ? prefix + line : "");
    const empty = "".split("").map((line: string): string =>
        options.start.test(line) ? prefix + line : "");
    return first.join("|") + "/" + second.join("|") + "/" + empty.join("|");
}

console.log(rewrite(rules, "x1,x2,x3"));
console.log(rewrite(rules, "x1,x2,x3"));

export {};

const rules = { start: /^x/g };

function rewrite(options: typeof rules, input: string): string {
    const prefix: string = "match:";
    return input.split(",").map((line: string, index: number): string => {
        const matched: boolean = options.start.test(line);
        if (!matched) return "";
        if (index > 0) return prefix + line + "!";
        return prefix + line;
    }).join("|");
}

console.log(rewrite(rules, "x1,x2,x3"));
console.log(rewrite(rules, "x1,x2,x3"));

export {};

function describe(pattern: string | RegExp): string {
    return typeof pattern === "string" ? pattern : pattern.source;
}

function check(pattern: string | RegExp, input: string): boolean {
    if ("string" !== typeof pattern) {
        return pattern.test(input);
    } else {
        return pattern === input;
    }
}

function mark(message: string): string {
    console.log(message);
    return message;
}

const shared = /a/g;
console.log(describe("literal"));
console.log(describe(shared));
console.log(check("text", "text"));
console.log(check(shared, mark("aba")), shared.lastIndex);
console.log(check(shared, "aba"), shared.lastIndex);

function splitBy(input: string, separator: string | RegExp, limit: number): string {
    return input.split(separator, limit).join("|");
}
console.log(splitBy("a,b,c", ",", 2));
console.log(splitBy("a,b,c", /(,)/, 2));
console.log(check(shared, "aba"), shared.lastIndex);

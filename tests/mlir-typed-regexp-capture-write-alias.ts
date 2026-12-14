export {};

function rewrite(text: string): string {
    const match = /a/.exec(text)!;
    const alias = match;
    match[0] = "changed";
    return alias[0];
}

console.log(rewrite("a"));

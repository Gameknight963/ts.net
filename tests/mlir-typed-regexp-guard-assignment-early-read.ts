export {};

function extract(input: string): string {
    let match;
    console.log(match === undefined);
    if (match = /a/.exec(input)) return match[0];
    return match === null ? "no match" : "unexpected";
}

console.log(extract("a"), extract("b"));

export {};

function extract(input: string): string {
    let match;
    if (match = /^(a)(.*)$/.exec(input)) {
        const suffix = /b/.exec(match[2]);
        return suffix ? match[0] : "no suffix";
    }
    return match === null ? "no match" : "unexpected";
}

console.log(extract("ab"), extract("ac"), extract("b"));

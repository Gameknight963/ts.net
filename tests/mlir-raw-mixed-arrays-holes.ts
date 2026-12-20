export {};

function count(path: (string | number | undefined)[]): number {
    let total = 0;
    for (const part of path) {
        if (part === undefined) total += 10;
        else if (typeof part === "string") total += part.length;
        else total += part;
    }
    return total;
}

console.log(count(["a", , 3]));
console.log(count([, "bb", , 4]));

function classify(path: (string | number | undefined)[]): number {
    let total = 0;
    for (const part of path) {
        if ("string" === typeof part) total += 1;
        if (typeof part !== "string") total += 10;
        if ("string" !== typeof part) total += 100;
        if (typeof part === "string") total += 1000;
    }
    return total;
}

console.log(classify(["a", 2, , undefined]));

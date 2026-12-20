export {};

function count(path: (string | number)[]): number {
    const aliased = arguments[0] as (string | number)[];
    aliased[0] = "changed";
    let total = 0;
    for (const part of path) {
        if (typeof part === "string") total += part.length;
        else total += part;
    }
    return total;
}

console.log(count(["a", 2]));

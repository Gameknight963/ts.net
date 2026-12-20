export {};

function count(path: (string | number)[]): number {
    let total = 0;
    for (const part of path) {
        if (typeof part === "string") total += part.length;
        else total += part;
    }
    return total;
}

const source: (string | number)[] = ["a", 2];
console.log(count(source));
console.log(count(["bb", 3]));

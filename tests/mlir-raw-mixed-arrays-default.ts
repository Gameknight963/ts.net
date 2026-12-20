export {};

function count(path: (string | number)[] = ["fallback", 3]): number {
    let total = 0;
    for (const part of path) {
        if (typeof part === "string") total += part.length;
        else total += part;
    }
    return total;
}

console.log(count(["a", 2]));
console.log(count());

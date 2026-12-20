export {};

let calls = 0;
function next(): number { return ++calls; }

function count(path: (string | number)[]): number {
    let total = 0;
    for (const part of path) {
        if (typeof part === "string") total += part.length;
        else total += part;
    }
    return total;
}

function run(): number {
    let total = 0;
    for (let i = 0; i < 3; i++) total += count(["a", next()]);
    return total;
}

console.log(run(), calls);

export {};

function read(path: (string | number)[]): number {
    let total = 0;
    for (const value of path) {
        if (typeof value === "string") total += value.length;
        else total += value;
    }
    return total;
}

function work(): number {
    let total = 0;
    for (let i = 0; i < 50000; i++) {
        total += read(["tasks", 1, "command"]);
        total += read(["compilerOptions", "target"]);
        total += read(["include", 0]);
        total += read(["tasks", 5, "command"]);
    }
    return total;
}

console.log(work());

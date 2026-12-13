export {};

function scan(source: string): { indexes: { "*": number; _: number }; length: number } {
    const indexes = { "*": -1, _: -1 };
    for (let index = 0; index < source.length; index++) {
        const key = source[index];
        if (key !== "*" && key !== "_" && key !== "~") continue;
        if (key === "~") {
            console.log("tilde", index);
        } else {
            indexes[key] = index;
        }
    }
    return { indexes, length: source.length };
}

function report(source: string): number {
    const result = scan(source);
    const indexes = result.indexes;
    return indexes["*"] * 10 + indexes._ + result.length;
}

function recordWrite(first: boolean): number {
    const pair = { left: 1, right: 2 };
    const key = first ? "left" : "right";
    const assigned = (pair[key] = value());
    return assigned + pair.left * 10 + pair.right;
}

function value(): number {
    console.log("value");
    return 4;
}

console.log(report("a*_~a*"), report("only text"));
console.log(recordWrite(true), recordWrite(false));

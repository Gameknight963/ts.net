export {};

function joined(separator?: string): string {
    const parts = [];
    parts.push("alpha", undefined);
    parts[4] = "omega";
    return parts.join(separator);
}

function defaultJoin(): string {
    const parts = [];
    parts.push("left", "right");
    return parts.join();
}

console.log(joined("|"));
console.log(joined());
console.log(defaultJoin());

export {};

function extracted(): string {
    const parts = [];
    parts.push("left");
    const join = parts.join;
    return join.call(parts, "|");
}

console.log(extracted());

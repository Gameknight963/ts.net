export {};

function appendNumber(values: (string | number)[]): string {
    values.push(17);
    return values.join("|");
}

function escaped(): string {
    const parts = [];
    parts.push("left");
    return appendNumber(parts);
}

console.log(escaped());

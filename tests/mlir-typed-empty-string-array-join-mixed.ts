export {};

function mixed(): string {
    const parts = [];
    parts.push("left");
    parts.push(17);
    return parts.join("|");
}

console.log(mixed());

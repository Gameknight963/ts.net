export {};

function size(value: string | { size: number }): number {
    if (typeof value === "string") return value.length;
    return value.size;
}

console.log(size("item"), size({ size: 9 }));

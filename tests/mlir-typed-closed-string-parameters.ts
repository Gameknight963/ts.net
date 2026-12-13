export {};

function inspect(value: string | { size: number }): string {
    if (typeof value === "string") return value + "!";
    return typeof value;
}

function indexed(index: number): string {
    const values: string[] = ["item"];
    return inspect(values[index]);
}

console.log(inspect("first"), indexed(0), indexed(1));

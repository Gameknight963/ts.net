export {};

function visit(values: string[]): string[] {
    const output: string[] = [];
    const alias: string[] = output;
    let previous: string | null = null;
    values.forEach((value: string): void => {
        if (previous != null) output.push(previous);
        previous = value;
    });
    return alias;
}

console.log(visit(["a", "b", "c"]).join(","));

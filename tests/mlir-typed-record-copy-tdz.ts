export {};

function argument(value: number): number {
    console.log("argument", value);
    return value;
}

function printMerged(): void {
    const merged = merge({ first: argument(1) }, { second: argument(2) });
    console.log(merged.first, merged.second);
}

printMerged();

const merge = <A, B>(left: A, right: B): A & B => {
    const result = {} as Record<string, unknown>;
    for (const key in left) result[key] = left[key];
    for (const key in right) result[key] = right[key];
    return result as A & B;
};

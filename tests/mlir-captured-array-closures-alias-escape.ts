function readAndReturn(values: number[]): number[] {
    const count = (): number => values.length;
    const alias = values;
    count();
    return alias;
}

console.log(readAndReturn([1, 2]).length);

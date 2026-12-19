function readAfterRebind(values: number[]): number {
    const count = (): number => values.length;
    const alias = values;
    values = [1, 2, 3];
    return count() * 10 + alias.length;
}

console.log(readAfterRebind([9]));

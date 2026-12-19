function readLength(values: number[]): number {
    const count = (): number => values.length;
    return count();
}

function readIndex(values: number[], index: number): number | undefined {
    const read = (): number | undefined => values[index];
    return read();
}

function readAfterMutation(values: number[]): number {
    const count = (): number => values.length;
    values.push(3);
    return count();
}

function readAfterAliasedMutation(values: number[]): number {
    const count = (): number => values.length;
    const alias = values;
    alias.push(3);
    const before = count();
    alias.push(4);
    return before * 10 + count();
}

console.log(readLength([1, 2]), readIndex([4, 5], 1), readIndex([8], 3),
    readAfterMutation([1, 2]), readAfterAliasedMutation([1, 2]));

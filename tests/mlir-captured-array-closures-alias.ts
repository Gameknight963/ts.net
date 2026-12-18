function readAfterAliasedMutation(values: number[]): number {
    const count = (): number => values.length;
    const alias = values;
    alias.push(3);
    return count();
}

console.log(readAfterAliasedMutation([1, 2]));

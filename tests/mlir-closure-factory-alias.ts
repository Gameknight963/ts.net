function readThroughAlias(value: number): number {
    function makeReader(): () => number {
        return () => value;
    }
    const alias = makeReader;
    return alias()();
}

console.log(readThroughAlias(4));

function keepOriginalFunction(value: number): number {
    let makeReader: () => () => number = function(): () => number {
        return () => value;
    };
    const alias = makeReader;
    makeReader = function(): () => number {
        return () => value + 100;
    };
    return alias()();
}

console.log(keepOriginalFunction(3));

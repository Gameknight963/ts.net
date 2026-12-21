function readThroughAlias(value: number): number {
    function makeReader(): () => number {
        return () => value;
    }
    const alias = makeReader;
    return alias()();
}

function readThroughAliasChain(value: number): number {
    function makeReader(): () => number {
        return () => value;
    }
    const first = makeReader;
    const second = first;
    return second()();
}

function readThroughDirectAndAlias(value: number): number {
    function makeReader(): () => number {
        return () => value;
    }
    const alias = makeReader;
    return makeReader()() + alias()();
}

console.log(readThroughAlias(4));
console.log(readThroughAliasChain(7));
console.log(readThroughDirectAndAlias(9));

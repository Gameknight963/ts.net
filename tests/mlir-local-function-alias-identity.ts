function compareAliasIdentity(value: number): boolean {
    function makeReader(): () => number {
        return () => value;
    }
    const alias = makeReader;
    return alias === makeReader;
}

console.log(compareAliasIdentity(11));

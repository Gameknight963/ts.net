function callCapturedAlias(value: number): number {
    function makeReader(): () => number {
        return () => value;
    }
    const alias = makeReader;
    function invoke(): number {
        return alias()();
    }
    return invoke();
}

console.log(callCapturedAlias(8));

function updateThroughFactory(initial: number): number {
    let value = initial;
    function makeUpdater(): () => number {
        return () => ++value;
    }
    const firstUpdater = makeUpdater();
    const secondUpdater = makeUpdater();
    const firstValue = firstUpdater();
    value += 5;
    const secondValue = secondUpdater();
    return firstValue + secondValue + value;
}

console.log(updateThroughFactory(2));

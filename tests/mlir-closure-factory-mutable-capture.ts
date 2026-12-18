function updateThroughFactory(initial: number): number {
    let value = initial;
    function makeUpdater(): () => number {
        return () => ++value;
    }
    const update = makeUpdater();
    const current = update();
    return current + value;
}

console.log(updateThroughFactory(2));

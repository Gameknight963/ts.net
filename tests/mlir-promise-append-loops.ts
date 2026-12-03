export {};

function append(source: Promise<number>, count: number, configure?: (target: Promise<number>[]) => void) {
    const pending = source;
    const values: Promise<number>[] = [];
    if (configure) configure(values);
    for (let i = 0; i < count; i++) values.push(pending.then(value => value + i));
    return values;
}

async function main() {
    let finish!: (value: number) => void;
    const pending = new Promise<number>(resolve => { finish = resolve; });
    const batch = append(pending, 2.5);
    console.log(batch.length, batch[0] !== batch[1]);
    finish(10);
    console.log((await Promise.all(batch)).join(','));
    console.log((await Promise.all(append(Promise.resolve(4), 3))).join(','));

    const observed = Promise.resolve(2);
    const effects: number[] = [];
    Object.defineProperty(observed, 'then', { get() { effects.push(2); return Promise.prototype.then; } });
    console.log(append(observed, 0).length, append(null as any, 0).length, effects.length);
    const configured = append(observed, 2, target => {
        Object.defineProperty(target, 'push', { get() { effects.push(1); return Array.prototype.push; } });
    });
    const configuredValues = await Promise.all(configured);
    console.log(effects.join(','), configuredValues.join(','));

    const species = Promise.resolve(6);
    let speciesReads = 0;
    Object.defineProperty(species, 'constructor', { value: {
        get [Symbol.species]() { speciesReads++; return Promise; }
    } });
    console.log((await Promise.all(append(species, 3))).join(','), speciesReads);
    try { await Promise.all(append(Promise.reject(9), 2)); }
    catch (error) { console.log('rejected', error); }
}
main();

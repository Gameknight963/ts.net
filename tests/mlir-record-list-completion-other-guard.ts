interface Row {
    count: number;
}

function done(synchronous: boolean): Row[] | undefined {
    const values: Row[] = [{ count: 42 }];
    if (!synchronous) return undefined;
    return values;
}

function step(synchronous: boolean): Row[] | true {
    return done(synchronous) || true;
}

function run(): void {
    const first = step(true);
    const second = step(false);
    if (first !== true) {
        console.log(first[0].count);
        console.log((second as Row[]).length);
    }
}

run();

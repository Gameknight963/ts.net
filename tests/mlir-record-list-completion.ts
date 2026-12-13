interface Row {
    count: number;
}

function done(asyncMode: boolean): Row[] | undefined {
    const values: Row[] = [{ count: 42 }];
    if (asyncMode) {
        console.log("queued");
        return undefined;
    }
    return values;
}

function step(ready: boolean, asyncMode: boolean, direct: boolean): Row[] | true | undefined {
    if (direct) return done(false);
    if (ready) return done(asyncMode) || true;
}

function run(ready: boolean, asyncMode: boolean, direct: boolean): void {
    const result = step(ready, asyncMode, direct);
    const alias = result;
    if (!alias) console.log("waiting");
    else if (true === alias) console.log("complete");
    else console.log("rows", alias[0].count);
}

run(false, false, false);
run(true, false, false);
run(true, true, false);
run(false, false, true);

function readMissing(): void {
    const result = step(false, false, false);
    if (result !== true) console.log((result as Row[]).length);
}

try {
    readMissing();
} catch {
    console.log("missing list");
}

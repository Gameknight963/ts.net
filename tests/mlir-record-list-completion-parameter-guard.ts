interface Row {
    count: number;
}

function make(count: number): Row[] {
    const rows: Row[] = [{ count }];
    return rows;
}

function run(asyncMode: boolean, ready: boolean): void {
    const done = (value: Row[]): Row[] | undefined => {
        if (asyncMode) {
            console.log("queued");
            return undefined;
        }
        return value;
    };
    const step = (): Row[] | true | undefined => {
        if (ready) return done(make(42)) || true;
    };

    if (asyncMode) {
        if (step()) console.log("complete");
    } else {
        const result = step();
        if (result) console.log("rows", (result as Row[])[0].count);
        else console.log("waiting");
    }
}

run(true, true);
run(false, true);
run(false, false);

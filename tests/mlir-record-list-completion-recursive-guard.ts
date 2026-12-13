interface Row {
    count: number;
}

function make(): Row[] {
    const rows: Row[] = [{ count: 42 }];
    return rows;
}

function run(asyncMode: boolean, recurse: boolean): Row[] | true | undefined {
    const done = (): Row[] | undefined => {
        if (asyncMode) return undefined;
        return make();
    };
    const step = (): Row[] | true => done() || true;

    if (recurse) {
        const result = run(true, false);
        if (!asyncMode && result) console.log("length", (result as Row[]).length);
        return result;
    }
    return step();
}

run(false, true);

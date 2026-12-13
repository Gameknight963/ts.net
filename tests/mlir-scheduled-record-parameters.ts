interface Row {
    count: number;
}

function make(count: number): Row[] {
    const rows: Row[] = [{ count }, { count: count + 10 }];
    return rows;
}

function run(count: number): void {
    const done = (value: Row[]): void => {
        queueMicrotask(() => {
            console.log("rebound", value[0].count);
            value = value.slice().reverse();
        });
        queueMicrotask(() => console.log("shared", value[0].count));
        value = value.slice().reverse();
        const first = value[0];
        first.count += 100;
    };
    const original = make(count);
    done(original);
    console.log("original", original[0].count, original[1].count);
    setTimeout(() => { done(make(count + 1)); }, 0);
}

run(3);
run(8);

function runWithReturn(count: number): void {
    const done = (value: Row[], later: boolean): Row[] | undefined => {
        value = value.slice().reverse();
        if (later) {
            queueMicrotask(() => console.log("scheduled", value[0].count));
            return undefined;
        }
        return value;
    };
    const sync = done(make(count), false);
    if (sync) console.log("returned", sync[0].count);
    setTimeout(() => { done(make(count + 1), true); }, 0);
}

runWithReturn(5);

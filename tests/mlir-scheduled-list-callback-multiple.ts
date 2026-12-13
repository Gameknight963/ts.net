interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function run(count: number, callback?: Visitor): void {
    const rows: Row[] = [{ count }];
    if (callback) {
        queueMicrotask(() => { callback(rows); });
    }
}

run(1);
run(2, rows => { console.log("first", rows[0].count); });
run(3, rows => { console.log("second", rows[0].count); });

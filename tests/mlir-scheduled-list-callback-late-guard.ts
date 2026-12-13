interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function run(count: number, callback?: Visitor): void {
    const rows: Row[] = [{ count }];
    queueMicrotask(() => {
        if (callback) callback(rows);
    });
}

run(1);
run(2, rows => { console.log("callback", rows[0].count); });

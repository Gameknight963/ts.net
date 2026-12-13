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

run(1, void console.log("evaluate absent callback"));
run(2, rows => { console.log("callback", rows[0].count); });

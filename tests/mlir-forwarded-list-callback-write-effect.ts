interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function run(count: number, callback?: Visitor): void {
    const rows: Row[] = [{ count }];
    if (callback) queueMicrotask(() => { callback(rows); });
}

function forward(count: number, callback?: Visitor): void {
    let current: Visitor | undefined = callback;
    run(count, current);
    current = void console.log("clear", count);
    run(count, current);
}

forward(1);
forward(2, rows => { console.log("callback", rows[0].count); });

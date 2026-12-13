interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function run(count: number, callback?: Visitor): void {
    const rows: Row[] = [{ count }];
    if (typeof callback === "function") queueMicrotask(() => { callback(rows); });
}

function forward(count: number, callback: Visitor | undefined = void console.log("default", count)): void {
    run(count, callback);
}

forward(1);
forward(2, undefined);
forward(3, rows => { console.log("callback", rows[0].count); });

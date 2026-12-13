interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function run(count: number, callback?: Visitor): void {
    const rows: Row[] = [{ count }];
    if (callback) setTimeout(() => { callback(rows); }, 0);
}

function forward(count: number, callback?: Visitor): void {
    const invoke = (): void => { run(count, alias); };
    if (count < 0) invoke();
    const alias: Visitor | undefined = callback;
    invoke();
}

forward(1);
forward(2, rows => { console.log("callback", rows[0].count); });
try {
    forward(-1);
} catch (error: unknown) {
    console.log(error instanceof ReferenceError);
}

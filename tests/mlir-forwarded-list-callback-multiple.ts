interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function make(count: number): Row[] {
    const rows: Row[] = [{ count }];
    return rows;
}

function run(count: number, callback?: Visitor): void {
    const done = (rows: Row[]): void => {
        if (callback) {
            queueMicrotask(() => { callback(rows); });
        }
    };
    done(make(count));
    setTimeout(() => { done(make(count + 1)); }, 0);
}

function forward(count: number, callback?: Visitor): void {
    run(count, callback);
}

forward(1);
forward(2, rows => { console.log("first", rows[0].count); });
forward(3, rows => { console.log("second", rows[0].count); });

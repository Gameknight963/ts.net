interface Row {
    count: number;
}

type Visitor = (rows: Row[] | undefined) => void;

function make(count: number): Row[] {
    const rows: Row[] = [{ count }];
    return rows;
}

function run(count: number, callback?: Visitor): Row[] | undefined {
    const done = (rows: Row[]): Row[] | undefined => {
        if (callback) {
            setTimeout(() => {
                if (rows[0].count >= 9) return callback(void console.log("abort effect"));
                callback(rows);
            }, 0);
            return undefined;
        }
        return rows;
    };
    if (count < 0) {
        setTimeout(() => { done(make(-count)); }, 0);
        return undefined;
    }
    return done(make(count));
}

const rows = run(1);
if (rows) console.log("omitted", rows[0].count);
for (let count = 8; count <= 9; count++) {
    run(-count, values => { if (values) console.log("callback", values[0].count); else console.log("aborted"); });
}

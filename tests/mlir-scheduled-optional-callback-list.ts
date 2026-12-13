interface Row {
    count: number;
}

type Visitor = (rows: Row[] | undefined) => void;

function make(count: number): Row[] {
    const rows: Row[] = [];
    if (count !== 10) rows.push({ count }, { count: count + 10 });
    return rows;
}

function run(count: number, callback?: Visitor): Row[] | undefined {
    const done = (value: Row[]): Row[] | undefined => {
        value = value.slice().reverse();
        if (callback) {
            setTimeout(() => {
                if (value.length !== 0 && value[0].count >= 19) return callback(undefined);
                callback(value);
            }, 0);
            return undefined;
        }
        return value;
    };
    if (count < 0) {
        setTimeout(() => { done(make(-count)); }, 0);
        return undefined;
    }
    return done(make(count));
}

function show(rows: Row[] | undefined): void {
    const result = rows;
    if (result) console.log("callback", result.length, result.length ? result[0].count : 0);
    else console.log("aborted");
}

const omitted = run(3);
if (omitted) console.log("omitted", omitted[0].count);
for (let i = 8; i <= 10; i++) run(-i, rows => { show(rows); });

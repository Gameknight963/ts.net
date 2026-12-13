interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function make(count: number): Row[] {
    const rows: Row[] = [{ count }, { count: count + 10 }];
    return rows;
}

function run(count: number, callback?: Visitor): Row[] | undefined {
    const done = (value: Row[]): Row[] | undefined => {
        value = value.slice().reverse();
        if (callback) {
            setTimeout(() => { callback(value); }, 0);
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

const omitted = run(3);
if (omitted) {
    report(omitted);
    console.log("after direct call", omitted[0].count);
}
const absent = run(5, undefined);
if (absent) console.log("absent", absent[0].count);
run(-8, report);
run(-4, report);
console.log("scheduled");
function report(rows: Row[]): void {
    console.log("callback", rows[0].count);
    const first = rows[0];
    first.count = first.count + 1;
}

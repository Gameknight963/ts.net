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

interface Options { label?: string; }

function route(count: number, entry: Visitor | Options = {}): Row[] | undefined {
    let callback: Visitor | undefined;
    if (typeof entry === "function") callback = entry;
    else if (typeof entry === "undefined") console.log("missing route");
    else console.log("object route");
    return run(count, callback);
}

function forward(count: number, entry: Visitor): Row[] | undefined {
    return route(count, entry);
}

const omitted = route(3);
if (omitted) console.log("omitted", omitted[0].count);
const absent = route(5, undefined);
if (absent) console.log("absent", absent[0].count);
forward(-8, report);
forward(-4, report);
function report(rows: Row[]): void {
    console.log("callback", rows[0].count);
}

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
            queueMicrotask(() => { callback(value); });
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

function forward(count: number, callback?: Visitor, alternate?: Visitor): Row[] | undefined {
    if (count < 0) run(count - 1, alternate);
    return run(count, callback);
}

class Relay {
    private send(count: number, callback?: Visitor): Row[] | undefined {
        return forward(count, callback);
    }

    go(count: number, callback?: Visitor): Row[] | undefined {
        const first: Visitor | undefined = callback;
        const second: Visitor | undefined = first;
        return this.send(count, second);
    }
}

const relay = new Relay();
const omitted = relay.go(3);
if (omitted) console.log("omitted", omitted[0].count);
const absent = relay.go(5, undefined);
if (absent) console.log("absent", absent[0].count);
relay.go(-8, rows => { console.log("callback", rows[0].count); });

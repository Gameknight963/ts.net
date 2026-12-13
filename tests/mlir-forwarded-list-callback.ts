interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

function make(count: number): Row[] {
    const rows: Row[] = [{ count }, { count: count + 10 }];
    return rows;
}

function run(count: number, callback: Visitor | undefined = undefined): Row[] | undefined {
    const done = (value: Row[]): Row[] | undefined => {
        value = value.slice().reverse();
        if ("undefined" === typeof callback) {
            return value;
        } else {
            queueMicrotask(() => { callback(value); });
            return undefined;
        }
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
        let second: Visitor | undefined;
        if (count < 0 && typeof first === "function") second = first;
        for (let i = 0; i < 2; i++) {
            let copy: Visitor | undefined;
            if (count < 0 && i === 0 && typeof first !== "undefined") copy = first;
            if (count < 0) this.send(count - i - 1, copy);
        }
        const result = this.send(count, second);
        second = undefined;
        if (count < 0) this.send(count - 1, second);
        return result;
    }
}

const relay = new Relay();
const omitted = run(3);
if (omitted) console.log("omitted", omitted[0].count);
const absent = run(5, undefined);
if (absent) console.log("absent", absent[0].count);
relay.go(-8, rows => { console.log("callback", rows[0].count); });

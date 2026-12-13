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
        let turns = 0;
        value = value.slice().reverse();
        if (callback) {
            (function next(): void {
                queueMicrotask(() => {
                    setTimeout(function (): void {
                        console.log("turn", ++turns);
                        if (turns < 2) {
                            next();
                            return;
                        }
                        return (callback as Visitor)(value);
                    }, 0);
                });
            }());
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

run(-8, rows => { console.log("callback", rows[0].count); });

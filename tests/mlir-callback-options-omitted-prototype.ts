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

interface CallbackOptions {
    callback?: Visitor;
    label?: string;
}

class CallbackRouter {
    readOptions(options: CallbackOptions): void {
        console.log("label", options.label ?? "none");
    }

    start(count: number, options: Visitor | CallbackOptions = {}): Row[] | undefined {
        let callback: Visitor | undefined;
        if (typeof options === "function") {
            callback = options;
            options = {};
        } else if ("callback" in options) {
            callback = options.callback;
        }
        this.readOptions(options);
        return run(count, callback);
    }
}

const router = new CallbackRouter();
function start(count: number, options?: Visitor | CallbackOptions): Row[] | undefined {
    return router.start(count, options);
}
Object.defineProperty(Object.prototype, "callback", {
    configurable: true,
    get(): Visitor {
        console.log("read inherited callback");
        return rows => { console.log("inherited callback", rows[0].count); };
    }
});
const omitted = start(3);
if (omitted) console.log("omitted", omitted[0].count);
const absent = start(5, undefined);
if (absent) console.log("undefined", absent[0].count);
start(-8, rows => { console.log("callback", rows[0].count); });
delete (Object.prototype as CallbackOptions).callback;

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
router.start(-8, rows => { console.log("callback", rows[0].count); });
router.start(-4, { label: "provided", get callback(): Visitor { console.log("read callback"); return rows => console.log("object callback", rows[0].count); } });

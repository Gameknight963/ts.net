interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;

interface Options {
    callback?: Visitor;
    offset?: number;
}

function make(count: number): Row[] {
    const rows: Row[] = [{ count }, { count: count + 10 }];
    return rows;
}

class Router {
    start(count: number, options: Visitor | Options = {}): Row[] | undefined {
        let callback: Visitor | undefined;
        if (typeof options === "function") {
            callback = options;
            options = {};
        } else if ("callback" in options) {
            callback = options.callback;
        }
        return this.run(count, options, callback);
    }

    run(count: number, options: Options, callback?: Visitor): Row[] | undefined {
        console.log("offset", options.offset ?? 0);
        const finish = (result: Row[]): Row[] | undefined => {
            if (callback) {
                setTimeout(() => { callback(result); }, 0);
                return undefined;
            }
            return result;
        };
        if (count < 0) {
            setTimeout(() => { finish(make(-count)); }, 0);
            return undefined;
        }
        return finish(make(count));
    }
}

const router = new Router();
function start(count: number, options?: Visitor | Options): Row[] | undefined {
    return router.start(count, options);
}

function report(rows: Row[]): void {
    console.log("callback", rows[0].count);
}

const shared = { callback: report, offset: (console.log("module option initialized"), 20) };
start(-2, shared);
start(-4, shared);
const callbackOnly = { callback: report };
start(-5, callbackOnly);
start(-6, { callback: report, offset: 30 });
start(-3, report);
const result = start(10, { offset: 5 });
if (result) console.log("sync", result[0].count);
start(11);

function startLocal(): void {
    const options = { callback: report, offset: (console.log("local option initialized"), 40) };
    start(-7, options);
    start(-8, options);
}

startLocal();
console.log("scheduled");

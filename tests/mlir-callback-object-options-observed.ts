interface Row {
    count: number;
}

type Visitor = (rows: Row[]) => void;
interface Options {
    callback?: Visitor;
}

function report(rows: Row[]): void {
    console.log("callback", rows[0].count);
}

class Router {
    start(options: Visitor | Options = {}): void {
        let callback: Visitor | undefined;
        if (typeof options === "function") {
            callback = options;
            options = {};
        } else if ("callback" in options) {
            callback = options.callback;
        }
        this.run(options, callback);
    }

    run(options: Options, callback?: Visitor): void {
        console.log("has original callback", options.callback === report);
        const rows: Row[] = [{ count: 3 }];
        if (callback) setTimeout(() => { callback(rows); }, 0);
    }
}

new Router().start({ callback: report });

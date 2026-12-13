interface Options {
    count: number;
}

function schedule(options: Options, alias: Options): void {
    setTimeout(() => {
        console.log("before callback write", options.count);
        options.count = options.count + 1;
    }, 0);
    setTimeout(() => { console.log("after callback write", alias.count); }, 0);
    options.count = options.count + 10;
}

const first: Options = { count: 1 };
const second: Options = { count: 100 };
schedule(first, first);
schedule(second, second);
console.log("after scheduling", first.count, second.count);

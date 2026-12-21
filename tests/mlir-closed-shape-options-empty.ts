interface Options {
    handler?: () => number;
}

function use(options: Options): number {
    if (options.handler) return options.handler();
    return 0;
}

function forward(options: Options): number {
    return use(options);
}

function entry(): number {
    return forward({});
}

console.log(entry());

interface Options {
    enabled?: boolean;
}

function update(options: Options): number {
    options.enabled = true;
    return options.enabled ? 1 : 0;
}

function forward(options: Options): number {
    return update(options);
}

console.log(forward({}));

interface Options {
    value?: number;
}

function read(options?: Options): number {
    return options && options.value || 5;
}

console.log(read({ value: 9 }));

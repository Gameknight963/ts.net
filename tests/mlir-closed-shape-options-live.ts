interface Options {
    tabSize?: number;
    insertSpaces?: boolean;
}

function read(options: Options): number {
    const get = (): number => options.tabSize ?? (options.insertSpaces ? 1 : 0);
    return get();
}

function forward(options: Options): number {
    return read(options);
}

console.log(forward({}), forward({ tabSize: 7 }), forward({ insertSpaces: true }));

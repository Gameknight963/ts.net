interface Options {
    tabSize?: number;
    keepLines?: boolean;
}

let order = "";
function override(): boolean {
    order += "override ";
    return false;
}

function format(options: Options): number {
    function read(): number {
        return options.keepLines ? options.tabSize ?? 0 : 1;
    }
    return read();
}

function copy(options: Options): number {
    return format({ ...options, keepLines: override() });
}

console.log(copy({ tabSize: 4 }), copy({ tabSize: 8 }), order);

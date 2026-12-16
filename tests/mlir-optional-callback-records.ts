interface Options {
    filter?: (name: string) => boolean;
}

interface Files {
    [path: string]: Uint8Array;
}

function unpack(options?: Options): Files {
    const files: Files = {};
    const filter = options && options.filter;
    if (!filter || filter('sample.txt')) files['sample.txt'] = new Uint8Array([65, 66]);
    return files;
}

function unpackWithFilter(filter: (name: string) => boolean): Files {
    const files: Files = {};
    if (filter('sample.txt')) files['sample.txt'] = new Uint8Array([65, 66]);
    return files;
}

function unpackWithOptionalFilter(options?: Options): Files {
    const files: Files = {};
    const filter = options && options.filter;
    if (!filter || filter('sample.txt')) files['sample.txt'] = new Uint8Array([65, 66]);
    return files;
}

const omitted = unpack();
const empty = unpack({});
const supplied = unpackWithFilter((name: string): boolean => name === 'sample.txt');
const optionalSupplied = unpackWithOptionalFilter({ filter: (name: string): boolean => name === 'sample.txt' });
console.log(omitted['sample.txt'].length, empty['sample.txt'].length,
    supplied['sample.txt'].length, optionalSupplied['sample.txt'].length);

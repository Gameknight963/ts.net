interface Options {
    value?: number;
    dictionary?: Uint8Array;
}

function consumeArray(array?: Uint8Array): number {
    if (array === undefined) return -1;
    return array.length;
}

function readDictionary(options?: Options): number {
    return consumeArray(options && options.dictionary);
}

function forwardDictionary(options?: Options): number {
    return readDictionary(options);
}

function readValue(options?: Options): number {
    return options && options.value || 5;
}

function forwardValue(options?: Options): number {
    return readValue(options);
}

console.log(forwardDictionary(), forwardDictionary({}), forwardValue(), forwardValue({}));

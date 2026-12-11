export {};

function copyWithLength(target: Uint8Array, source?: Uint8Array): void {
    const length = source && source.length;
    if (length) target.set(source!, 1);
    console.log(typeof length, length, target[1]);
}

function copyWithDirectTest(target: Uint8Array, source?: Uint8Array): void {
    if (source && source.length) target.set(source, 1);
    console.log(target[1]);
}

function copyWithSavedLength(target: Uint8Array, source?: Uint8Array): void {
    const length = source && source.length;
    source = new Uint8Array([9]);
    if (!length) console.log("skipped", target[1]);
    else {
        target.set(source, 1);
        console.log(length, target[1]);
    }
}

copyWithLength(new Uint8Array(4));
copyWithLength(new Uint8Array(4), new Uint8Array(0));
copyWithLength(new Uint8Array(4), new Uint8Array([7, 8]));
copyWithDirectTest(new Uint8Array(4));
copyWithDirectTest(new Uint8Array(4), new Uint8Array([4]));
copyWithSavedLength(new Uint8Array(4));
copyWithSavedLength(new Uint8Array(4), new Uint8Array([1, 2]));

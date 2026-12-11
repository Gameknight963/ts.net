export {};

function showLength(source?: Uint8Array): void {
    const length = source && source.length;
    console.log(typeof length, length === undefined, length === null, length === ("" as unknown));
}

showLength();
showLength(null as unknown as Uint8Array);
showLength("" as unknown as Uint8Array);

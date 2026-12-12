export {};

type Source = Uint8Array | "" | undefined;

function copy(target: Uint8Array, source?: Source): void {
    let length = source && source.length;
    length = 1;
    if (length) {
        // @ts-expect-error The overwritten test does not narrow source.
        target.set(source, 1);
    }
}

function inspect(text?: "" | "bytes"): void {
    const target = new Uint8Array(3);
    target[0] = 17;
    const source = text && target.subarray(0, 1);
    try {
        copy(target, source);
        console.log(target[0], target[1]);
    } catch {
        console.log("copy failed");
    }
}

inspect();
inspect("");
inspect("bytes");

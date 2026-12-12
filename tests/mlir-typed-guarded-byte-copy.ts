export {};

type Source = Uint8Array | "" | undefined;

function copy(target: Uint8Array, offset: number, source?: Source): void {
    const length = source && source.length;
    if (length) {
        target.set(source, offset);
    }
}

function inspect(offset: number, text?: "" | "-" | "bytes"): void {
    const target = new Uint8Array(6);
    target[1] = 3;
    target[2] = 5;
    target[3] = 7;
    const source = text && target.subarray(1, text === "-" ? 1 : 4);
    const header: { source: Source } = { source };
    copy(target, offset, header.source);
    console.log(target[1], target[2], target[3], target[4], target[5]);
}

inspect(-1);
inspect(-1, "");
inspect(-1, "-");
inspect(2, "bytes");
try {
    inspect(4, "bytes");
} catch {
    console.log("range error");
}

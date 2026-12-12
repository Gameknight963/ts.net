export {};

function observe(value: number): string {
    while (value) value >>>= 8;
    return typeof value;
}

function inspect(text?: "" | "bytes"): void {
    const view = text && new Uint8Array(16);
    const length = view && view.length;
    // @ts-expect-error An unguarded observation must still see empty string or undefined.
    console.log(view === "", observe(length));
}

inspect();
inspect("");
inspect("bytes");

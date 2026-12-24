function growAndUpdate(bytes?: Uint8Array): number {
    const ensure = (size: number): void => {
        if (!bytes) bytes = new Uint8Array(size);
        bytes[0] += 1;
        if (size > bytes.length) {
            const grown = new Uint8Array(size);
            grown.set(bytes);
            bytes = grown;
        }
    };
    ensure(3);
    ensure(5);
    return bytes![0] * 100 + bytes!.length;
}

const supplied = new Uint8Array([10, 2]);
console.log(growAndUpdate(), growAndUpdate(supplied), supplied[0], supplied.length);

export {};

type Header = { offset: number };

function writeHeader(count: number, index: number): number {
    const headers: Header[] = [];
    let offset = 0;
    for (let i = 0; i < count; i++) {
        headers.push({ offset });
        offset += 2;
    }

    const bytes = new Uint8Array(8);
    let destination = headers[index].offset;
    let value = 513;
    while (value !== 0) {
        bytes[destination] = value;
        destination++;
        value >>>= 8;
    }
    return bytes[2] * 10 + bytes[3];
}

console.log(writeHeader(3, 1));
try {
    writeHeader(1, 1);
} catch {
    console.log("missing header");
}

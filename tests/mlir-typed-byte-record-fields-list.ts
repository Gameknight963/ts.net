export {};

type ExtraFields = Record<string, Uint8Array>;
type Header = { offset: number; extra?: ExtraFields };

function copyExtra(output: Uint8Array, extra?: ExtraFields): number {
    if (!extra) return -1;
    let offset = 0;
    for (const key in extra) {
        const bytes = extra[key];
        output.set(bytes, offset);
        offset += bytes.length;
    }
    return offset;
}

function headerSize(header: Header, output: Uint8Array): number {
    const fields = header.extra;
    const copied = copyExtra(output, fields);
    let length = 0;
    for (const key in fields) length += fields[key].length;
    return header.offset + copied + length;
}

function makeHeader(offset: number): Header {
    if (offset === 0) return { offset };
    return { offset, extra: { 10: new Uint8Array([7, 8]), 2: new Uint8Array([3]) } };
}

function outputBuffer(): Uint8Array {
    console.log("output argument");
    return new Uint8Array(4);
}

function process(index: number): void {
    const headers: Header[] = [];
    headers.push({ offset: 30 });
    headers.push(makeHeader(12), makeHeader(0));
    const header = headers[index];
    if (index === 3) {
        console.log(copyExtra(outputBuffer(), header.extra));
        return;
    }
    console.log(headerSize(header, outputBuffer()), copyExtra(outputBuffer(), header.extra));
}

process(0);
process(1);
process(2);
process(3);

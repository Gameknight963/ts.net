export {};

const merge = <A, B>(left: A, right: B): A & B => {
    const result = {} as Record<string, unknown>;
    for (const key in left) result[key] = left[key];
    for (const key in right) result[key] = right[key];
    return result as A & B;
};

type ExtraFields = Record<number, Uint8Array>;
type Header = { offset: number; size: number; extra?: ExtraFields };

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
    return header.offset + copyExtra(output, header.extra);
}

function mark(value: number): number {
    console.log("field", value);
    return value;
}

function makeHeader(offset: number): Header {
    return merge({ offset: mark(3), size: mark(8) },
        { offset: mark(offset), extra: { 10: new Uint8Array([7, 8]), 2: new Uint8Array([3]) } });
}

function copyHeaders(): void {
    const output = new Uint8Array(4);
    const headers: Header[] = [];
    headers.push({ offset: 30, size: 0 });
    headers.push(makeHeader(12));
    for (let i = 0; i < headers.length; i++) {
        const header = headers[i];
        console.log(headerSize(header, output), output[0], output[1], output[2]);
    }
}

type Pair = { tag: number; value?: number };
function select(overwrite: boolean): Pair {
    if (overwrite) return merge({ tag: 1, value: 7 }, { value: undefined });
    return merge({ tag: 2, value: 7 }, {});
}

copyHeaders();
const first = select(true);
const second = select(false);
console.log(first.tag, first.value ?? -1, second.tag, second.value ?? -1);

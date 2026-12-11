export {};

type Extras = Record<string, Uint8Array>;
type Header = { offset: number; extra?: Extras };

function extraLength(extra?: Extras): number {
    let length = 0;
    for (const key in extra) length += extra[key].length;
    return length;
}

function headerSize(header: Header): number {
    const extra = header.extra;
    if (extra) console.log("present");
    return header.offset + extraLength(extra);
}

function header(offset: number, explicit: boolean): Header {
    if (explicit) return { offset, extra: undefined };
    return { offset };
}

console.log(headerSize(header(12, false)));
console.log(headerSize(header(24, true)));

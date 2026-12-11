export {};

type ExtraFields = Record<number, Uint8Array>;
type Header = { offset: number; extra?: ExtraFields };

function countExtra(extra?: ExtraFields): number {
    if (!extra) return -1;
    let count = 0;
    for (const key in extra) count += extra[key].length;
    return count;
}

function inspectHeader(header: Header): void {
    console.log(Object.hasOwn(header, "extra"), header.offset + countExtra(header.extra));
}

inspectHeader({ offset: 30 });
inspectHeader({ offset: 30, extra: undefined });
inspectHeader({ offset: 12, extra: { 10: new Uint8Array([7, 8]) } });

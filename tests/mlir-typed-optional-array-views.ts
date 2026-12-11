export {};

const bytes = new Uint8Array([97, 23, 28, 91]);

function read(data?: Uint8Array): number {
    if (data === undefined) return -1;
    return data.length === 0 ? 0 : data[0];
}

function route(data?: Uint8Array): number {
    if (data === undefined) return read();
    return read(data);
}

function choose(data?: Uint8Array): number {
    const selected = data || bytes;
    return selected[0];
}

function fallback(): Uint8Array {
    console.log("default");
    return new Uint8Array([7]);
}

function withDefault(data: Uint8Array = fallback()): number {
    return data.length === 0 ? 0 : data[0];
}

console.log(read(bytes), read(bytes.subarray(1, 3)), read(bytes.subarray(1, 1)), read(undefined), read());
console.log(route(bytes.subarray(2)), route());
console.log(choose(bytes.subarray(1)), choose());
console.log(withDefault(bytes.subarray(1)), withDefault(), withDefault(bytes.subarray(1, 1)));

let encoded = 0;

function encodeLabel(label: string): Uint8Array {
    encoded++;
    return label === "-" ? new Uint8Array(0) : new TextEncoder().encode(label);
}

function describeLabel(label?: string): void {
    const data = label && encodeLabel(label);
    if (data) console.log(data.length, data[0]);
    else console.log("missing");
}

function guardedTail(start: number): number {
    const tail = start && bytes.subarray(start);
    if (!tail) return -1;
    return tail.length;
}

describeLabel();
describeLabel("");
describeLabel("-");
describeLabel("π");
console.log(encoded, guardedTail(0), guardedTail(2), guardedTail(4));

function inspectLabelValue(label?: string): void {
    const data = label && encodeLabel(label);
    console.log(typeof data, data === undefined, data === "", !!data);
    console.log(typeof (data && data.length));
    if (data !== undefined) console.log(data.length);
}

inspectLabelValue();
inspectLabelValue("");
inspectLabelValue("-");
inspectLabelValue("π");
console.log(encoded);

function inspectTail(label?: string): void {
    const tail = label && bytes.subarray(bytes.length);
    console.log(typeof tail, tail === "", !!tail);
    if (tail) console.log(tail.length);
}

inspectTail();
inspectTail("");
inspectTail("present");

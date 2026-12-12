export {};

type Entry = { bytes: Uint8Array; id: number };

function makeEntry(bytes: Uint8Array, id: number): Entry {
    return { bytes, id };
}

function offset(): number {
    console.log("offset");
    return 1;
}

function copyEntry(index: number): void {
    const backing = new Uint8Array([3, 4, 5]);
    const entries: Entry[] = [];
    entries.push(makeEntry(backing, 1), makeEntry(backing.subarray(1), 2));
    const output = new Uint8Array(4);
    backing[1] = 7;
    const entry = entries[index];
    output.set(entry.bytes, offset());
    console.log(entry.id, entry.bytes.length, entry.bytes[0], output[1], output[2], output[3]);
}

function copyTupleEntry(index: number): void {
    const backing = new Uint8Array([3, 4, 5]);
    const files: Record<string, [Uint8Array, number]> = {};
    files["raw"] = [backing, 10];
    files["view"] = [backing.subarray(1), 20];
    const entries: Entry[] = [];
    for (const key in files) {
        const [bytes, id] = files[key];
        entries.push({ bytes, id });
    }
    backing[1] = 7;
    const entry = entries[index];
    const output = new Uint8Array(4);
    output.set(entry.bytes, offset());
    console.log(entry.id, output[1], output[2], output[3]);
}

function windowBytes(bytes: Uint8Array): Uint8Array {
    return new Uint8Array(bytes.subarray(1));
}

function copyAllocatedEntry(index: number): void {
    const source = new Uint8Array([11, 22, 33]);
    const words = new Uint16Array([256, 513]);
    const entries: Entry[] = [];
    entries.push({ bytes: windowBytes(source), id: 1 });
    entries.push({ bytes: new Uint8Array(words), id: 2 });
    entries.push({ bytes: windowBytes(new Uint8Array(1)), id: 3 });
    source[1] = 80;
    words[1] = 90;
    const entry = entries[index];
    const output = new Uint8Array(4);
    output.set(entry.bytes, 1);
    console.log(entry.id, entry.bytes.length, output[1], output[2]);
}

copyAllocatedEntry(0);
copyAllocatedEntry(1);
copyAllocatedEntry(2);
copyTupleEntry(0);
copyTupleEntry(1);
copyEntry(0);
copyEntry(1);
copyEntry(2);

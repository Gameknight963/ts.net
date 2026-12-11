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

copyEntry(0);
copyEntry(1);
copyEntry(2);

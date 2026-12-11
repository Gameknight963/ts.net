export {};

type Entry = { bytes?: Uint8Array; id: number };

function copyEntries(): void {
    const bytes = new Uint8Array([3, 4, 5]);
    const entries: Entry[] = [];
    entries.push({ bytes, id: 1 }, { id: 2 });
    const output = new Uint8Array(4);
    for (let i = 0; i < entries.length; i++) {
        const entry = entries[i];
        output.set(entry.bytes!, 1);
        console.log(entry.id, output[1]);
    }
}

try {
    copyEntries();
} catch (error) {
    console.log(error instanceof TypeError);
}

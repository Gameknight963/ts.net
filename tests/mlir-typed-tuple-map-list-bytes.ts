export {};

type Input = Record<string, Uint8Array | [Uint8Array, number]>;
type Entry = { bytes: Uint8Array; id: number };

function copyBytes(bytes: Uint8Array): Uint8Array {
    return new Uint8Array(bytes.subarray(0));
}

function encode(input: Input): void {
    const files: Record<string, [Uint8Array, number]> = {};
    for (const key in input) {
        let data = input[key], id = 0;
        if (Array.isArray(data)) id = data[1], data = data[0];
        files["file/" + key] = [data, id];
    }
    const list: Entry[] = [];
    for (const key in files) {
        const [bytes, id] = files[key];
        const data = bytes.length > 1 ? copyBytes(bytes) : bytes;
        list.push({ bytes: data, id });
    }
    const output = new Uint8Array(3);
    for (let i = 0; i < list.length; ++i) {
        const entry = list[i];
        output.set(entry.bytes, 1);
        console.log(entry.id, output[1], output[2]);
    }
}

function view(): Uint8Array {
    const backing = new Uint8Array([0, 4, 5]);
    return backing.subarray(1);
}

encode({ raw: new Uint8Array([3]), tuple: [view(), 8] });

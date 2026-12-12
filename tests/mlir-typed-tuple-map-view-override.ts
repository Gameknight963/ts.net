export {};

type Entries = Record<string, [Uint8Array, number]>;

function print(entries: Entries): void {
    for (const key in entries) {
        let value: Uint8Array | [Uint8Array, number] = entries[key];
        if (Array.isArray(value)) value = value[0];
        if (ArrayBuffer.isView(value)) console.log(key, value[0]);
        else console.log(key, "other", typeof value);
    }
}

const constructor = new Uint8Array(1).buffer.constructor as typeof ArrayBuffer;
constructor.isView = (_value: unknown): _value is ArrayBufferView => {
    console.log("custom view test");
    return false;
};
print({ file: [new Uint8Array([4]), 8] });

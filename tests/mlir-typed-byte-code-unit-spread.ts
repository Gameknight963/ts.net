export {};

const bytes = new Uint8Array([0, 127, 128, 233, 255]);
const text = String.fromCharCode(...bytes);
console.log(text.length, text.charCodeAt(0), text.charCodeAt(2), text.charCodeAt(4));

function viewOffset(): number {
    console.log("view offset");
    return 1;
}

const view = bytes.subarray(viewOffset(), 4);
const viewText = String.fromCharCode(...view);
console.log(viewText.length, viewText.charCodeAt(0), viewText.charCodeAt(1), viewText.charCodeAt(2));
console.log(String.fromCharCode(...bytes.subarray(5)).length);

function makeRecord(source: Uint8Array): { bytes: Uint8Array } {
    return { bytes: new Uint8Array(source.subarray(1, 4)) };
}

function makeViewRecord(source: Uint8Array): { bytes: Uint8Array } {
    return { bytes: source.subarray(1, 4) };
}

const record = makeRecord(bytes);
bytes[1] = 42;
const viewRecord = makeViewRecord(bytes);
const recordText = String.fromCharCode(...record.bytes);
bytes[2] = 44;
const viewRecordText = String.fromCharCode(...viewRecord.bytes);
console.log(recordText.length, recordText.charCodeAt(0), recordText.charCodeAt(1), recordText.charCodeAt(2));
console.log(viewRecordText.length, viewRecordText.charCodeAt(0), viewRecordText.charCodeAt(1), viewRecordText.charCodeAt(2));

export {};

let builds = 0;
function make() {
    builds++;
    const values = new Uint16Array(2);
    values[1] = 18;
    return { values, alias: values };
}

function readEarly(): number {
    return first[1];
}

try {
    console.log(readEarly());
} catch {
    console.log("uninitialized");
}

const { alias: first, values: second } = make();
first[1] = 27;
console.log(second[1], builds);

function local(): number {
    let { values: value, values: sameValue } = make();
    sameValue[0] = 43;
    return value[0];
}
console.log(local(), builds);

function codes(words: Uint16Array, start: number) {
    const view = words.subarray(start).subarray(0, 2);
    return { count: view.length, values: view, present: true };
}

const words = new Uint16Array([128, 513, 600, 1027]);
const { values: window, count, present } = codes(words, 1);
window[0] = 300;
window[2] = 999;
console.log(count, present, words[1], words[3], window[2]);

const sourceView = words.subarray(1, 3);
const narrowed = new Uint8Array(sourceView);
sourceView[1] = 999;
console.log(narrowed.length, narrowed[0], narrowed[1], words[2]);

const sharedBytes = new Uint8Array([7]);
let initializerOrder = 0;
function noteInitializer(digit: number): number {
    initializerOrder = initializerOrder * 10 + digit;
    return digit;
}

function makeBytes(size: number): { buffer: Uint8Array; alias: Uint8Array; first: number; second: number } {
    if (size === 0)
        return { buffer: sharedBytes, first: noteInitializer(1), alias: sharedBytes, second: noteInitializer(2) };
    if (size < 0) throw new Error("invalid size");
    const buffer = new Uint8Array(size);
    buffer[0] = ((value: number): number => value + 1)(size);
    return { second: noteInitializer(3), alias: buffer, first: noteInitializer(4), buffer };
}

function bumpBytes(bytes: Uint8Array, increase: number): number {
    bytes[0] += increase;
    return bytes[0];
}
function bumpReused(): number {
    return bumpBytes(reused, 1);
}
function bumpLocal(): number {
    const { buffer } = makeBytes(2);
    return bumpBytes(buffer, 2);
}

console.log(bumpBytes(new Uint8Array([5]), 1));
try { console.log(bumpReused()); } catch { console.log("uninitialized bytes"); }
const { buffer: reused, alias: sameBytes, first: zeroFirst, second: zeroSecond } = makeBytes(0);
reused[0] = 8;
const { buffer: freshBytes, first: freshFirst, second: freshSecond } = makeBytes(2);
console.log(sharedBytes[0], sameBytes[0], zeroFirst, zeroSecond, freshBytes[0], freshFirst, freshSecond, initializerOrder);
console.log(bumpReused(), sharedBytes[0], sameBytes[0], bumpLocal());
try { makeBytes(-1); } catch { console.log("caught invalid size"); }

function labelBuffer(label: string): { label: string; buffer: Uint8Array } {
    const buffer = new Uint8Array(label.length);
    return { label: label + "", buffer };
}

function readLocalLabel(input: string): boolean {
    const { label: text, buffer } = labelBuffer(input);
    return text === input && text.length === buffer.length;
}

const { label: moduleLabel, buffer: moduleBuffer } = labelBuffer("zip");
console.log(moduleLabel, moduleLabel.length, moduleBuffer.length);
console.log(readLocalLabel(""), readLocalLabel("entry"));

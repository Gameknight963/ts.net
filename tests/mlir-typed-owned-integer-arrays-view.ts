export {};

const source = new Uint16Array(1);
const bytes = new Uint8Array(source.buffer);
bytes[0] = 1;
bytes[1] = 2;
console.log(source[0], bytes[0], bytes[1]);

function readPastWindows(index: number): number {
    const values = new Uint16Array([3, 5, 7]);
    const first = values.subarray(0, 2);
    const second = values.subarray(1, 3);
    const windows = [first, second];
    try { return windows[index].length; }
    catch { return -1; }
}
console.log(readPastWindows(1), readPastWindows(2), readPastWindows(0.5));

class ByteListener {
    private readonly onData: (data: Uint8Array, final: boolean) => void;

    constructor(onData: (data: Uint8Array, final: boolean) => void) {
        this.onData = onData;
    }

    push(data: Uint8Array, final: boolean): number {
        this.onData(data, final);
        return data.length;
    }
}

const plus = new ByteListener((data: Uint8Array, final: boolean): void => {
    data[0] += final ? 1 : 2;
});
const times = new ByteListener((data: Uint8Array, final: boolean): void => {
    data[0] *= final ? 3 : 4;
});
const firstOnly = new ByteListener((data: Uint8Array): void => {
    data[0] += 5;
});
const buffer = new Uint8Array([5, 7, 9]);
const slice = buffer.subarray(1);

console.log(plus.push(buffer, false), times.push(slice, true));
console.log(plus.push(slice, true), times.push(buffer, false));
console.log(firstOnly.push(slice, false));
console.log(buffer[0], buffer[1], buffer[2]);

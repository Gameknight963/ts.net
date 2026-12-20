export {};

function windowSum(data: Uint8Array): number {
    let total: number = 0;
    for (let i: number = 0; i + 2 < data.length; ++i)
        total += data[i] + data[i + 1] + data[i + 2];
    return total;
}

function singleSum(data: Uint8Array): number {
    let total: number = 0;
    for (let i: number = 0; i + 0 < data.length; ++i)
        total += data[i];
    return total;
}

function emptyWindow(data: Uint8Array): number {
    let total: number = 0;
    for (let i: number = 0; i + 100 < data.length; ++i)
        total += data[i];
    return total;
}

function changingArray(data: Uint8Array): number {
    let total: number = 0;
    for (let i: number = 0; i + 2 < data.length; ++i) {
        data = new Uint8Array(0);
        total += data[i];
    }
    return total;
}

function overrun(data: Uint8Array): number {
    let total: number = 0;
    for (let i: number = 0; i + 2 < data.length; ++i)
        total += data[i + 3];
    return total;
}

function run(size: number): void {
    const data: Uint8Array = new Uint8Array(size);
    for (let i: number = 0; i < size; ++i) data[i] = i + 1;
    console.log(size, windowSum(data), singleSum(data), emptyWindow(data));
}
run(0);
run(1);
run(2);
run(3);
run(8);
console.log(changingArray(new Uint8Array(4)));
console.log(overrun(new Uint8Array(4)));

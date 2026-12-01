export {};
function make(data: Uint8Array): (index: number) => number {
    const shift1 = 1, shift2 = 2, mask = 31;
    return index => (data[index] ^ (data[index + 1] << shift1) ^ (data[index + 2] << shift2)) & mask;
}
const callback = make(new Uint8Array([5, 9, 13, 17, 21, 25, 29, 33]));
function work(): number {
    let sum = 0;
    for (let i = 0; i < 100000; i++) sum += callback(i & 3);
    return sum;
}
console.log(work());

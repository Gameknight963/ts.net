export {};
function maskedSum(bytes: Uint8Array, count: number, shift: number, bits: number): number {
    const first = shift;
    const second = shift + shift;
    const mask = bits;
    const at = (index: number): number =>
        (bytes[index] ^ (bytes[index + 1] << first) ^ (bytes[index + 2] << second)) & mask;
    let sum = 0;
    for (let index = 0; index < count; ++index) sum += at(index);
    return sum;
}
function changingMask(count: number): number {
    let first = 1, second = 3;
    const calc = (index: number): number => ((index << first) ^ (index << second)) | 0;
    let sum = 0;
    for (let index = 0; index < count; ++index) {
        first += 1;
        second -= 1;
        sum += calc(index);
    }
    return sum;
}
function beforeInitialization(count: number): number {
    const calc = (index: number): number => (index << first) & mask;
    let sum = 0;
    for (let index = 0; index < count; ++index) sum += calc(index);
    const first = 2;
    const mask = 31;
    return sum + calc(3);
}
function fractionalCapture(value: number, count: number): number {
    const shift = value;
    const mask = value + 3;
    const calc = (index: number): number => ((index << shift) & mask) + shift;
    let sum = 0;
    for (let index = 0; index < count; ++index) sum += calc(index);
    return sum;
}
const bytes = new Uint8Array([3, 5, 7, 11, 13]);
console.log(maskedSum(bytes, 3, 2, 255), maskedSum(bytes, 6, -1, -1));
console.log(maskedSum(bytes, 3, 2 ** 32 + 1, 255), maskedSum(bytes, 3, NaN, 255));
console.log(maskedSum(bytes, 4, undefined as unknown as number, 255));
console.log(maskedSum(bytes.subarray(1), 5, 1, 63), maskedSum(bytes, 0, 1, 63));
console.log(changingMask(6));
console.log(beforeInitialization(0));
try { beforeInitialization(1); }
catch (error) { console.log((error as Error).name); }
console.log(fractionalCapture(1.5, 4), fractionalCapture(-0, 4));

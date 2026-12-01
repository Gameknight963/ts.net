export {};
const values: number[] = new Array<number>(16384).fill(0);
function work(): number {
    const data = values;
    const length = data.length;
    let total = 0;
    for (let pass = 0; pass < 20; pass++) {
        for (let i = 0; i < length; i++) data[i] = i * 17 + pass;
        total += data[0] + data[length >>> 1] + data[length - 1];
    }
    return total;
}
console.log(work());

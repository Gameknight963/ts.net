export {};
const source = new Uint16Array(16384);
const target = new Uint16Array(16384);
for (let i = 0; i < source.length; i++) source[i] = i * 17;

function work(): number {
    let total = 0;
    for (let pass = 0; pass < 20; pass++) {
        for (let i = 0; i < target.length; i++) {
            target[i & 16383] = source[(i + pass * 97) & 32767];
        }
        total += target[0] + target[target.length >>> 1] + target[target.length - 1];
    }
    return total;
}
console.log(work());

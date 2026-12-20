function sizeOf(length: number): number {
    const array: Uint32Array = new Uint32Array(length);
    return array.length;
}

function sideEffect(): void {
    let calls = 0;
    const array: Uint32Array = new Uint32Array((calls += 1) + 2.8);
    array[0] = -1;
    console.log(array.length, array[0], array[2], calls);
}

sideEffect();
console.log(sizeOf(2.9), sizeOf(NaN), sizeOf(-0));
const fractional: Uint32Array = new Uint32Array(1.9);
console.log(fractional.length);
try { sizeOf(-1); } catch { console.log('range'); }
try { sizeOf(Infinity); } catch { console.log('range'); }

export {};

function prefix(bytes: Uint8Array, first: number, distance: number, limit: number): number {
    let length = 0;
    for (; length < limit && bytes[first + length] === bytes[first + length - distance]; ++length) {}
    return length;
}

const backing = new Uint8Array([9, 1, 2, 1, 2, 1, 3, 9]);
const view = backing.subarray(1, 7);
console.log(prefix(view, 2, 2, 4), prefix(view, 0, -2, 4));
console.log(prefix(view, 6, -1, 3), prefix(view, 5, -1, 3));
console.log(prefix(view, 5.5, 2, 3), prefix(view, 2, 2, 1.5));
console.log(prefix(view, 2, 2, 0 / 0), prefix(view.subarray(1, 1), 0, 0, 3));

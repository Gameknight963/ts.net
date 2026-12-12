export {};

function eight(index: number): number {
    console.log("rhs", index);
    return 8;
}

function writeFlags(flag?: boolean): number {
    const bytes = new Uint8Array(3);
    let index = 0;
    // @ts-expect-error JavaScript coerces the value when storing a typed-array element.
    bytes[index++] = flag && eight(index);
    // @ts-expect-error JavaScript coerces the right operand of bitwise or.
    bytes[index++] = 2 | (flag && eight(index));
    // @ts-expect-error The true arm stores 1 after coercion.
    bytes[index++] = flag || 9;
    // @ts-expect-error Missing and false have different numeric values.
    const scaled = (flag && 8) * 2;
    console.log(bytes[0], bytes[1], bytes[2], index, scaled !== scaled);
    return index;
}

console.log(writeFlags(true), writeFlags(false), writeFlags());

function keyValues(key: string): number {
    console.log(+key, -key, ~key);
    return 1 / +key;
}

console.log(keyValues("0x10"), keyValues("-0.5"), keyValues("invalid"));
console.log(1 / +"-0", 1 / +"  ");

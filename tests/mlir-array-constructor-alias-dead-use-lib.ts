const U16 = Uint16Array;

function unusedConstructorValue(): typeof Uint16Array {
    return U16;
}

export function makeValues(): Uint16Array {
    return new U16(4);
}

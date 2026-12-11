export {};

function checkShadow(ArrayBuffer: { isView(value: unknown): boolean }): boolean {
    return ArrayBuffer.isView(7);
}

console.log(checkShadow({ isView: () => true }));

const alias = ArrayBuffer;
alias.isView = (_: unknown): _ is ArrayBufferView => false;
console.log(ArrayBuffer.isView(new Uint8Array([1])));

function makeReader(bytes: Uint8Array): (index: number) => number {
    bytes = new Uint8Array([7, 8]);
    return (index: number): number => bytes[index];
}

const firstInput: Uint8Array = new Uint8Array([11, 22]);
const first: (index: number) => number = makeReader(firstInput);
const second: (index: number) => number = makeReader(new Uint8Array([33, 44]));
firstInput[0] = 99;
console.log(first(0), first(1), second(0), second(1));

export {};

function mark(label: string, value: number): number {
    console.log(label);
    return value;
}

function inspectNumber(value?: number): void {
    console.log(Number.isNaN(value), Number.isFinite(value), Number.isInteger(value), Number.isSafeInteger(value));
}

inspectNumber();
const numbers: number[] = [6];
inspectNumber(numbers[2]);
inspectNumber(NaN);
inspectNumber(Infinity);
inspectNumber(-0);
inspectNumber(1.5);
inspectNumber(9007199254740991);
inspectNumber(-9007199254740991);
inspectNumber(9007199254740992);
inspectNumber(-9007199254740992);
console.log(Number.isNaN("NaN"), Number.isFinite("3"), Number.isInteger(true), Number.isSafeInteger(null));
// @ts-expect-error JavaScript accepts omitted arguments.
console.log(Number.isInteger());
// @ts-expect-error JavaScript evaluates extra arguments and ignores their values.
console.log(Number.isInteger(mark("first predicate argument", 2), mark("ignored predicate argument", 0)));
console.log(Number.isNaN(void mark("undefined predicate argument", 0)));

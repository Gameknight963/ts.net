export {};
function temporal(): any {
    const read = () => C.name;
    class C { [read()](): number { return 1; } }
    return C;
}
class FieldReader {
    value = 3;
    read(): number { return this.value; }
}
const reading = new FieldReader();
const readField = reading.read;
let readerEffects = 0;
function readerArgument(): number { readerEffects++; return 0; }
console.log(reading.read(), (reading.read as any)(readerArgument()), readerEffects);
console.log(readField.call({ value: 11 }), readField.bind({ value: 12 })());
Object.defineProperty(reading, 'value', { get() { readerEffects++; return 9; }, configurable: true });
console.log(reading.read(), readerEffects);
Object.defineProperty(reading, 'read', { get() { readerEffects++; return readField; }, configurable: true });
console.log(reading.read(), readerEffects);
delete (reading as { value?: number }).value;
Object.setPrototypeOf(reading, { value: 14 });
console.log(reading.read());

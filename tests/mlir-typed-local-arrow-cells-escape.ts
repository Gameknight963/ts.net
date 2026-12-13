export {};

function setup(): () => number {
    let total: number = 0;
    let step: number = 1;
    const advance = (): number => {
        total += step++;
        return total;
    };
    const read = (): number => total;
    advance();
    return read;
}

console.log(setup()(), setup()());

function rebindFromArrow(source: string): number {
    const write = () => { source += "x"; };
    const read = () => source.length;
    const before = read();
    write();
    return before * 10 + read();
}

console.log(rebindFromArrow("ab"));

function countWithRange(range: { offset: number } | undefined): number {
    const read = (): number => range ? range.offset : 0;
    return read();
}

function passRange(range: { offset: number } | undefined): number {
    return countWithRange(range);
}

console.log(passRange(undefined), countWithRange({ offset: 8 }));

function returnSplitReader(text: string): () => string {
    const fields = text.split(",");
    const next = (): string => fields[0];
    return next;
}

console.log(returnSplitReader("alpha,beta")());

function readByteRecord(): number {
    const bytes = new Uint8Array([3, 5]);
    function asRecord(): { value: number } { return { value: bytes[0] }; }
    function take(): number { return asRecord().value; }
    return take();
}

console.log(readByteRecord());

function fillByteRecord(): number {
    const bytes = new Uint8Array([3, 5]);
    function fill(record: { value: number }): void { record.value = bytes[0]; }
    function take(): number {
        const record = { value: 0 };
        fill(record);
        return record.value;
    }
    return take();
}

console.log(fillByteRecord());

class ReboundMethodArray {
    score(values: string[]): string {
        const read = (): string => values[0];
        const replace = (): void => { values = ["second"]; };
        const first = read();
        replace();
        return first + " " + read();
    }
}

const initialValues = ["first"];
console.log(new ReboundMethodArray().score(initialValues), initialValues[0]);

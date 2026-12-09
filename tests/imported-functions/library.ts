console.log("library initialized");

function twice(value: number): number {
    return value * 2;
}

export function calculate(value: number): number {
    return twice(value) + 1;
}

export const makeCounter = (): (() => number) => {
    let count: number = 0;
    return (): number => ++count;
};

export function dormantFunction(): number {
    const counter: () => number = makeCounter();
    return counter() + counter();
}

class Reader {
    read(): number {
        return dormantFunction();
    }
}

export class DormantReader {
    private reader: Reader = new Reader();

    read(): number {
        return this.reader.read();
    }
}

function dormantCycleA(): number {
    return dormantCycleB();
}

function dormantCycleB(): number {
    return dormantCycleA() + dormantFunction();
}

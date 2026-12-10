console.log("library initialized");

const unusedCache: Record<string, string> = {};
const unusedQueue: unknown[] = [];
export const unusedCodes = { aborted: 1, nested: { timedOut: 2 } } as const;

function twice(value: number): number {
    return value * 2;
}

export function calculate(value: 0): number;
export function calculate(value: number): number;
export function calculate(value: number): number {
    return twice(value) + 1;
}

export const makeCounter = (): (() => number) => {
    unusedCache["counter"] = "created";
    unusedQueue.push(unusedCache);
    let count: number = 0;
    return (): number => ++count;
};

export function dormantFunction(): number {
    const counter: () => number = makeCounter();
    return counter() + counter();
}

export function dormantOverload(value: 0): number;
export function dormantOverload(value: number): number;
export function dormantOverload(value: number): number {
    const discarded: { read?: number } = { read: 1 };
    delete discarded.read;
    const proxy = new Proxy({ value }, {});
    return dormantFunction() + proxy.value;
}

export function counterFrom(initial: number) {
    return { read: (): number => ++initial };
}

class Reader {
    read(): number {
        return dormantFunction();
    }
}

export class DormantReader {
    static compression: number = 8;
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

export default (): number => dormantOverload(0);

export interface CounterOptions { size?: number; }
type CounterCallback = (size: number) => void;

export function unusedCounterView(value: CounterOptions | CounterCallback): number {
    return (value as CounterOptions).size ?? 0;
}

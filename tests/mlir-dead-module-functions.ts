export {};

function deadOuter(): () => number {
    return deadInner();
}

function deadInner(): () => number {
    let count: number = 0;
    return (): number => ++count;
}

function live(value: number): number {
    return liveInner(value);
}

function liveInner(value: number): number {
    return value + 1;
}

const call: (value: number) => number = live;
console.log(call(2));

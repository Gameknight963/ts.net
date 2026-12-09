export {};

console.log("before");
const settled = Promise.resolve(1);
const child = settled.then((value: number): number => {
    console.log(value);
    Promise.resolve(3).then((nested: number): number => {
        console.log(nested);
        return nested;
    });
    return 4;
});
settled.then((value: number): number => {
    console.log(value + 1);
    return value;
});
child.then((value: number): number => {
    console.log(value);
    return value;
});

function subscribe(): number {
    const parent = Promise.resolve(10);
    for (let i = 0; i < 3; i++)
        parent.then((value: number): number => value + i).then((value: number): number => {
            console.log(value);
            return value;
        });
    return 0;
}

subscribe();

function settleFromCallback(): number {
    const ready = Promise.resolve(20);
    ready.then((value: number): number => {
        let finish!: (value: number) => void;
        const pending = new Promise<number>(resolve => { finish = resolve; });
        pending.then((value: number): number => { console.log(value); return value; });
        pending.then((value: number): number => { console.log(value + 1); return value; });
        console.log("settle from callback");
        finish(value);
        return value;
    });
    ready.then((value: number): number => { console.log("ready sibling"); return value; });
    return 0;
}

settleFromCallback();
queueMicrotask(() => {
    console.log("microtask");
    queueMicrotask(() => { console.log("nested microtask"); });
});
Promise.resolve(30).then((value: number): number => {
    console.log(value);
    return value;
});
queueMicrotask(() => { console.log("sibling microtask"); });
console.log("after");

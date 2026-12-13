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

let state: number = 1;
function delay(): number {
    console.log("delay");
    return 0;
}
setTimeout(function () {
    console.log("first", state);
    queueMicrotask(() => { console.log("after first"); });
    setTimeout(() => { console.log("nested"); }, 0);
}, delay());
setTimeout((): number => { console.log("second"); return state; }, void console.log("default delay"));
queueMicrotask(() => { console.log("before timers"); });
state = 2;
console.log("scheduled", state);

function scheduleWithState(initial: number, label: string): void {
    let value: number = initial;
    setTimeout(() => console.log(label, value, initial), (value += 1, 0));
    queueMicrotask(() => { value += 2; });
    initial += 4;
    value += 3;
}
scheduleWithState(10, "first state");
scheduleWithState(20, "second state");

function scheduleNested(initial: number): void {
    let value: number = initial;
    setTimeout(() => {
        queueMicrotask(() => {
            setTimeout(() => console.log("nested state", value), 0);
        });
        value += 1;
    }, 0);
    value += 10;
}
scheduleNested(30);
scheduleNested(40);

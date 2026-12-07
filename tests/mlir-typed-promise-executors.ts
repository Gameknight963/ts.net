export {};

function argument(value: number): number {
    console.log("argument");
    return value;
}

function subscribe(input: number): number {
    let finish!: (value: number) => void;
    try {
        finish(argument(input));
    } catch {
        console.log("unset resolver");
    }
    const pending = new Promise<number>(resolve => {
        console.log("executor");
        finish = resolve;
    });
    pending.then((value: number): number => {
        console.log(value);
        return value;
    });
    finish(input);
    finish(input + 1);
    return input;
}

subscribe(10);
subscribe(20);

function checkOrder(): number {
    let finish!: (value: number) => void;
    const pending = new Promise<number>(resolve => { finish = resolve; });
    pending.then((value: number): number => {
        console.log("first");
        Promise.resolve(value).then((nested: number): number => {
            console.log("nested");
            return nested;
        });
        return value;
    });
    pending.then((value: number): number => {
        console.log("second");
        return value;
    });
    finish(50);
    pending.then((value: number): number => {
        console.log("late");
        return value;
    });
    return 0;
}

checkOrder();

new Promise<number>(resolve => resolve(30)).then((value: number): number => {
    console.log(value);
    return value;
});

new Promise<number>(resolve => {
    resolve(40);
    const callbacks: (() => number)[] = [() => 0];
    callbacks[1]();
}).then((value: number): number => {
    console.log(value);
    return value;
});

console.log("synchronous");

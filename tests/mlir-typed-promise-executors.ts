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

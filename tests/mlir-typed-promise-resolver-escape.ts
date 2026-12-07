export {};

function run(): number {
    let finish!: (value: number) => void;
    const pending = new Promise<number>(resolve => { finish = resolve; });
    const ready = Promise.resolve(20);
    pending.then((value: number): number => { console.log(value); return value; });
    ready.then((value: number): number => { finish(value); return value; });
    return 0;
}

run();

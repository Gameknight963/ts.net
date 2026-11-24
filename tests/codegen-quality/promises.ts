export {};
function work(): Promise<number> {
    let finish!: (value: number) => void;
    const pending = new Promise<number>(resolve => { finish = resolve; });
    const values: Promise<number>[] = [];
    for (let i = 0; i < 10000; i++) values.push(pending.then(value => value + i));
    finish(1);
    return Promise.all(values).then(values => {
        let sum = 0;
        for (const value of values) sum += value;
        return sum;
    });
}
work().then(value => console.log(value));

export {};

function run(): number {
    let first!: (value: number) => void;
    let second!: (value: number) => void;
    const a = new Promise<number>(resolve => { first = resolve; });
    const b = new Promise<number>(resolve => { second = resolve; });

    const children: Promise<number>[] = [a];
    children.push(b, a);
    const combined = Promise.all(children);
    combined.then((values: number[]): number => {
        let total = 0;
        for (const value of values) {
            console.log(value);
            total += value;
            if (values.length === 3) values[3] = 5;
        }
        return total;
    }).then((total: number): number => {
        console.log(total);
        return total;
    });
    Promise.all([]).then((values: number[]): number => {
        console.log(values.length);
        return 0;
    });
    second(20);
    first(10);
    b.then((value: number): number => {
        console.log("late");
        return value;
    });
    console.log("synchronous");
    return 0;
}

run();

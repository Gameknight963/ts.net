export {};

function makeCounter(seed: number): (delta: number) => number {
    let total: number = seed;
    let first: boolean = true;
    return (delta: number): number => {
        total += delta;
        if (first) {
            first = false;
            total++;
        }
        if (delta < 0) throw new Error("negative delta");
        return total;
    };
}

function run(seed: number): number {
    let add: (delta: number) => number = makeCounter(seed);
    const other: (delta: number) => number = makeCounter(10);
    const alias: (delta: number) => number = add;
    const nested: number = add(alias(1));
    const independent: number = other(3);
    let afterThrow: number = -1;
    try {
        alias(-1);
    } catch {
        afterThrow = add(0);
    }
    return 10000 * nested + 100 * independent + afterThrow + makeCounter(2)(4);
}

console.log(run(0), run(2));

function makeStepper(seed: number): (advance: number) => number | undefined {
    let position = seed, end = position + 2, first = true;
    return function step(advance: number): number | undefined {
        if (first) {
            first = false;
            return step(advance + 1);
        }
        position += advance;
        return position <= end ? position : undefined;
    };
}

function testSteppers(): void {
    const left = makeStepper(3);
    const right = makeStepper(10);
    console.log(left(0), right(1), left(1), left(1), right(1));
}

testSteppers();

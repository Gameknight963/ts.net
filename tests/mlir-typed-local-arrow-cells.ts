export {};

function processRows(count: number): number {
    let sourceRow: number = 0;
    let headerPending: boolean = true;
    const consume = (skip: boolean): number => {
        sourceRow++;
        if (headerPending) {
            headerPending = false;
            return 0;
        }
        return skip ? 0 : sourceRow;
    };
    const fail = (): number => {
        sourceRow += 10;
        throw new Error("stop");
    };

    let total: number = 0;
    for (let i: number = 0; i < count; ++i) total += consume(i === 2);
    sourceRow += 2;
    total += consume(++sourceRow < 0);
    try {
        fail();
    } catch {
        total += consume(false);
    }
    return 100 * total + sourceRow;
}

console.log(processRows(5), processRows(2));

export {};

function report(seed: number): number {
    const skip: boolean = seed < 0;
    const initial: number = seed * 2;
    function makeProcessor(): (row: readonly string[]) => number {
        let seen: number = initial;
        return (row: readonly string[]): number => {
            seen++;
            return skip ? seen : seen + row[0].length;
        };
    }
    const rows: string[][] = [];
    rows.push(["first"]);
    const process: (row: readonly string[]) => number = makeProcessor();
    const alias: (row: readonly string[]) => number = process;
    const other: (row: readonly string[]) => number = makeProcessor();
    return process(rows[0]) * 100 + alias(rows[0]) * 10 + other(rows[0]);
}

function arrowFactory(delta: number): number {
    const makeCounter = (): (() => number) => {
        let seen: number = 0;
        return (): number => {
            seen += delta;
            return seen;
        };
    };
    const count: () => number = makeCounter();
    return count() * 10 + count();
}

console.log(report(-1), report(2), arrowFactory(3));

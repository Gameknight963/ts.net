export {};

function initial(): number {
    console.log("create processor");
    return 0;
}

function report(limit: number): number {
    const adjustment: number = limit + 1;
    function makeProcessor(): (row: readonly string[]) => number {
        let count: number = initial();
        return (row: readonly string[]): number => {
            if (row[0].length > limit) count++;
            return count;
        };
    }

    const parse = (rows: readonly string[][], read: boolean): number => {
        if (!read) return adjustment;
        const next: (row: readonly string[]) => number = makeProcessor();
        return next(rows[0]) * 10 + next(rows[1]) + adjustment;
    };

    const rows: string[][] = [];
    rows.push(["long"], ["two"]);
    return parse(rows, false) + parse(rows, true) * 100 + parse(rows, true);
}

console.log(report(2), report(3));

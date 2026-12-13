export {};

interface Row { rank: number; label: string }

function scan(count: number): void {
    const rows: Row[] = [];
    for (let i: number = 0; i < count; ++i) rows.push({ rank: i * 2, label: "row" });
    const some: boolean = rows.some((row: Row, i: number): boolean =>
        (console.log("some", i, row.label), row.rank > i));
    const every: boolean = rows.every((row: Row, i: number): boolean =>
        (console.log("every", i), row.rank < 2));
    console.log(some, every);
}

scan(3);
scan(0);

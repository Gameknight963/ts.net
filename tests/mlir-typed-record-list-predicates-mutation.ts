export {};

interface Row { rank: number }

const rows: Row[] = [{ rank: 0 }, { rank: 1 }, { rank: 2 }];
console.log(rows.some((row: Row, i: number, original: Row[]): boolean => {
    if (i === 0) original.length = 1;
    console.log(i);
    return row.rank === 2;
}));

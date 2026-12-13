export {};

interface Row { rank: number }

function matches(): boolean {
    const rows: Row[] = [{ rank: 0 }, { rank: 1 }];
    return rows.some((row: Row): boolean => row.rank === 1);
}

const previous = Array.prototype.some;
try {
    Array.prototype.some = () => false;
    console.log(matches());
} finally {
    Array.prototype.some = previous;
}
console.log(matches());

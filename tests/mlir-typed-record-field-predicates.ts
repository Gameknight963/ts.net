export {};

interface Row { rank: number }
interface Group { rows: Row[] }

function scan(fill: boolean): void {
    const group: Group = { rows: [] };
    if (fill) group.rows.push({ rank: 1 }, { rank: 3 });
    console.log(group.rows.some((row: Row): boolean => row.rank === 3),
        group.rows.every((row: Row): boolean => row.rank < 3));
}

scan(true);
scan(false);

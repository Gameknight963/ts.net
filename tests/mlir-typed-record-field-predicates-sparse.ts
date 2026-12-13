export {};

interface Row { rank: number }
interface Group { rows: Row[] }

function scan(): void {
    const group: Group = { rows: [] };
    group.rows.push({ rank: 1 });
    group.rows = [, { rank: 3 }] as Row[];
    console.log(group.rows.some((row: Row, i: number): boolean =>
        (console.log(i), row.rank === 3)));
}

scan();

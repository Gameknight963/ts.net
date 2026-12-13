export {};

interface Row { rank: number }

function makeRow(present: boolean): Row {
    return present ? { rank: 1 } : undefined as unknown as Row;
}

function matches(present: boolean): boolean {
    const rows: Row[] = [];
    rows.push(makeRow(present));
    return rows.some((row: Row): boolean => row.rank === 1);
}

console.log(matches(true));
try {
    matches(false);
} catch (error) {
    console.log(error instanceof TypeError);
}

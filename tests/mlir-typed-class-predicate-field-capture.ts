type Row = { enabled: boolean; score: number };

class Matcher<T> {
    limit: number;

    constructor(limit: number) {
        this.limit = limit;
    }

    matches(rows: Row[]): boolean {
        const enabled = rows.filter((row: Row): boolean => row.enabled);
        return enabled.some((row: Row): boolean => row.score > this.limit);
    }
}

const low = new Matcher<string>(2);
const high = new Matcher<number>(5);
const rows: Row[] = [
    { enabled: false, score: 100 },
    { enabled: true, score: 3 },
    { enabled: true, score: 7 },
];

console.log(low.matches(rows), high.matches(rows));
low.limit = 8;
console.log(low.matches(rows), high.matches(rows));

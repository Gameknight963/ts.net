export {};

type Entry = { value: number };

function scan(offset: number, scans: number): number {
    const entries: Entry[] = [
        { value: offset + 1 }, { value: offset + 2 }, { value: offset + 3 },
        { value: offset + 4 }, { value: offset + 5 }, { value: offset + 6 },
        { value: offset + 7 }, { value: offset + 8 },
    ];
    let total: number = 0;
    for (let pass: number = 0; pass < scans; pass++) {
        for (let index: number = 0; index < entries.length; index++) {
            total += entries[index].value;
        }
    }
    return total;
}

function work(): number { return scan(1, 25000); }
console.log(work());

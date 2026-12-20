class PairCompare {
    private compareValues: (a: number, b: number) => boolean;

    constructor(compareValues: (a: number, b: number) => boolean) {
        this.compareValues = compareValues;
    }

    compare(a: number, b: number): boolean {
        return this.compareValues(a, b);
    }
}

function makePair(limit: number): PairCompare {
    return new PairCompare((a: number, b: number): boolean => a + limit < b);
}

const pair = makePair(4);
console.log(pair.compare(2, 7), pair.compare(3, 7));

class PairCompare {
    offset = 2;
    private compareValues: (a: number, b: number) => boolean;

    constructor(compareValues: (a: number, b: number) => boolean) {
        this.compareValues = compareValues;
    }

    compare(a: number, b: number): boolean {
        return this.compareValues(a, b);
    }
}

const pair = new PairCompare(function(this: PairCompare, a: number, b: number): boolean {
    return a + this.offset < b;
});
console.log(pair.compare(2, 6), pair.compare(2, 5));

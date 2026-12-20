class PairCompare {
    private compareValues: (a: number, b: number) => boolean;

    constructor(compareValues: (a: number, b: number) => boolean) {
        this.compareValues = compareValues;
    }

    compare(a: number, b: number): boolean {
        return this.compareValues(a, b);
    }
}

const ascending = new PairCompare((a: number, b: number): boolean => a < b);
const descending = new PairCompare((a: number, b: number): boolean => a > b);
console.log(ascending.compare(3, 5), descending.compare(3, 5));

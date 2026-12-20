class PairCompare {
    private compareValues: (a: number, b: number) => boolean;

    constructor(compareValues: (a: number, b: number) => boolean) {
        this.compareValues = compareValues;
    }

    compare(a: number, b: number): boolean {
        return this.compareValues(a, b);
    }
}

const values: number[] = [5];
const pair = new PairCompare((a: number, b: number): boolean =>
    typeof b === "undefined" ? a === 7 : a < b);
console.log(pair.compare(3, values[0]), pair.compare(7, values[1]), pair.compare(2, 1));

class FallbackPicker<T> {
    private compare!: (a: T, b: T) => boolean;

    constructor(compare: (a: T, b: T) => boolean) {
        this.compare = compare || FallbackPicker.defaultCompare;
    }

    private static defaultCompare<T>(a: T, b: T): boolean { return a < b; }
    first(a: T, b: T): boolean { return this.compare(a, b); }
}

const picker = new FallbackPicker<number>((a: number, b: number): boolean => a > b);
const other = new FallbackPicker<number>((a: number, b: number): boolean => a < b);
console.log(picker.first(5, 2), picker.first(2, 5), other.first(2, 5));

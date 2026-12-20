class NullablePicker<T> {
    private compare!: (a: T, b: T) => boolean;

    constructor(compare: (a: T, b: T) => boolean) {
        this.compare = compare || NullablePicker.defaultCompare;
    }

    private static defaultCompare<T>(a: T, b: T): boolean { return a < b; }
    first(a: T, b: T): boolean { return this.compare(a, b); }
}

const normal = new NullablePicker<number>((a: number, b: number): boolean => a > b);
const fallback = new NullablePicker<number>(null as any);
console.log(normal.first(5, 2), fallback.first(2, 5));

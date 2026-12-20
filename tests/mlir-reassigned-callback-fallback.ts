class ReassignedPicker {
    private compare!: (a: number, b: number) => boolean;

    constructor(compare: (a: number, b: number) => boolean) {
        compare = null as any;
        this.compare = compare || ReassignedPicker.defaultCompare;
    }

    private static defaultCompare(a: number, b: number): boolean { return a < b; }
    first(a: number, b: number): boolean { return this.compare(a, b); }
}

console.log(new ReassignedPicker((a: number, b: number): boolean => a > b).first(2, 5));

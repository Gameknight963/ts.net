class GuardedComparator {
    private compare!: (a: number, b: number) => boolean;
    private values!: number[];

    constructor(compare: (a: number, b: number) => boolean) {
        if (!(this instanceof GuardedComparator)) return new GuardedComparator(compare);
        this.values = [];
        this.compare = compare;
    }

    private static unused(a: number, b: number): boolean { return a < b; }

    add(value: number): void { this.values.push(value); }
    firstIsSmaller(): boolean { return this.compare(this.values[0], this.values[1]); }
}

const comparator = new GuardedComparator((a: number, b: number): boolean => a < b);
comparator.add(2);
comparator.add(5);
console.log(comparator.firstIsSmaller());

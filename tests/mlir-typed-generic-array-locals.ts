class QueueWithLocal<T> {
    private values: T[];
    private compare: (a: T, b: T) => boolean;

    constructor(compare: (a: T, b: T) => boolean) {
        this.values = [];
        this.compare = compare;
    }

    set(index: number, value: T): void { this.values[index] = value; }
    get(index: number): T | undefined { return this.values[index]; }

    moveFirst(): void {
        const first = this.values[0];
        if (this.compare(first, first)) this.values[1] = first;
    }
}

const empty = new QueueWithLocal<number>((a: number, b: number): boolean => {
    console.log(a, b);
    return false;
});
empty.moveFirst();

const filled = new QueueWithLocal<number>((a: number, b: number): boolean => a === b);
filled.set(0, 5);
filled.moveFirst();
console.log(filled.get(0), filled.get(1));

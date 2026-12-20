class Heap<T> {
    private values: T[] = [];
    private size: number = 0;
    private less: (a: T, b: T) => boolean;

    constructor(less: (a: T, b: T) => boolean) { this.less = less; }

    heapify(values: T[]): void {
        this.values = values;
        this.size = values.length;
        var index;
        for (index = this.size >> 1; index >= 0; index--) this.down(index);
    }

    private down(index: number): void {
        const value = this.values[index];
        while (index * 2 + 1 < this.size) {
            let child = index * 2 + 1;
            if (child + 1 < this.size && this.less(this.values[child + 1], this.values[child])) child++;
            if (!this.less(this.values[child], value)) break;
            this.values[index] = this.values[child];
            index = child;
        }
        this.values[index] = value;
    }

    at(index: number): T | undefined { return this.values[index]; }
}

const values: number[] = [5, 4, 3, 2, 1];
const heap = new Heap<number>((a: number, b: number): boolean => a < b);
heap.heapify(values);
console.log(heap.at(0), heap.at(1), heap.at(2), values[0]);

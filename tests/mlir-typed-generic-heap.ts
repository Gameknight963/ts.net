class Heap<T> {
    private values: T[];
    private size: number;
    private less: (a: T, b: T) => boolean;

    constructor(less: (a: T, b: T) => boolean) {
        this.values = [];
        this.size = 0;
        this.less = less;
    }

    add(value: T): void {
        let child = this.size;
        this.size += 1;
        while (child > 0) {
            const parent = (child - 1) >> 1;
            const parentValue = this.values[parent];
            if (!this.less(value, parentValue)) break;
            this.values[child] = parentValue;
            child = parent;
        }
        this.values[child] = value;
    }

    poll(): T | undefined {
        if (this.size === 0) return undefined;
        var answer = this.values[0];
        this.size -= 1;
        if (this.size > 0) {
            const tail = this.values[this.size];
            let parent = 0;
            while (true) {
                let child = (parent << 1) + 1;
                if (child >= this.size) break;
                let selected = this.values[child];
                const right = child + 1;
                if (right < this.size && this.less(this.values[right], selected)) {
                    child = right;
                    selected = this.values[right];
                }
                if (!this.less(selected, tail)) break;
                this.values[parent] = selected;
                parent = child;
            }
            this.values[parent] = tail;
        }
        return answer;
    }
}

const heap = new Heap<number>((a: number, b: number): boolean => a < b);
heap.add(8);
heap.add(1);
heap.add(6);
heap.add(3);
heap.add(5);
heap.add(2);
heap.add(9);
heap.add(4);
heap.add(7);
for (let i = 0; i < 10; i++) console.log(heap.poll());

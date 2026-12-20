class MaybeQueue<T> {
    private items: T[] = [];
    private size: number = 0;
    peek(): T | null | undefined {
        if (this.size < 0) return null;
        if (this.size === 0) return undefined;
        return this.items[0];
    }
    add(value: T): void {
        this.items[0] = value;
        this.size = 1;
    }
}
const queue = new MaybeQueue<number>();
console.log(queue.peek());
queue.add(3);
console.log(queue.peek());

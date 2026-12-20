class Queue<T> {
    private items: T[] = [];
    add(value: T): void { this.items.push(value); }
    last(): T | undefined {
        var answer = this.items[0];
        answer = this.items[1];
        return answer;
    }
}
const queue = new Queue<number>();
queue.add(4);
queue.add(7);
console.log(queue.last());

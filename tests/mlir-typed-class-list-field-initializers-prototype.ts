export {};

class Queue {
    private items: { text: string }[] = [];
    add(text: string): void { this.items.push({ text }); }
    size(): number { return this.items.length; }
}

const push = Array.prototype.push;
try {
    Array.prototype.push = function (this: unknown[], ..._items: unknown[]): number { return this.length; };
    const queue = new Queue();
    queue.add("ignored");
    console.log(queue.size());
} finally {
    Array.prototype.push = push;
}

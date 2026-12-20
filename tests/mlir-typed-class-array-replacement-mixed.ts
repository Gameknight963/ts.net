class Bag<T> {
    values: T[] = [];
    replace(values: T[]): void { this.values = values; }
    first(): T | undefined { return this.values[0]; }
}

const bag = new Bag<number>();
bag.replace([3]);
bag.replace(["wrong"] as any);
console.log("done");

class Queue<T> {
    private values!: T[];
    constructor() {
        console.log("before");
        this.values = [];
    }
    first(): T | undefined { return this.values[0]; }
}
console.log(new Queue<number>().first());

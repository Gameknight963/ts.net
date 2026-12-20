class Box<T> {
    private value: T;
    constructor(value: T) { this.value = value; }
    static same<U>(first: U, second: U): boolean { return first === second; }
    get(): T { return this.value; }
}

const same = Box.same;
console.log(new Box<number>(3).get(), same<number>(2, 2));

class Box<T> {
    private value: T;
    constructor(value: T) { this.value = value; }
    static same<U>(first: U, second: U): boolean { return first === second; }
    get(): T { return this.value; }
}

const box = new Box<number>(3);
const constructor = box.constructor as typeof Box;
console.log(box.get(), constructor.same<number>(2, 2));

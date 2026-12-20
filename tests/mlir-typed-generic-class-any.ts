class Box<T> {
    private value!: T;
    constructor(value: T) { this.value = value; }
    get(): T { return this.value; }
}

const input: any = 42;
console.log(new Box<number>(input).get());

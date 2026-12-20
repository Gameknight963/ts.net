class Box<T> {
    private value!: T;
    constructor(value: T) { this.value = value; }
    get(): T { return this.value; }
}

const numberBox = new Box<number>(42);
const textBox = new Box<string>("hello");
console.log(numberBox.get(), textBox.get());

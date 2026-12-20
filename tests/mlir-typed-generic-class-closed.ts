class NumberBox<T> {
    private value!: T;
    constructor(value: T) { this.value = value; }
    get(): T { return this.value; }
}

class TextBox<T> {
    private value!: T;
    constructor(value: T) { this.value = value; }
    get(): T { return this.value; }
}

class BooleanBox<T> {
    private value!: T;
    constructor(value: T) { this.value = value; }
    get(): T { return this.value; }
}

const first = new NumberBox<number>(42);
const second = new NumberBox<number>(7);
const text = new TextBox<string>("hello");
const flag = new BooleanBox<boolean>(true);
console.log(first.get(), second.get(), text.get(), flag.get());

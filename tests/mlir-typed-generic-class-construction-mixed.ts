export {};

class Box<T> {
    value: T;
    constructor(value: T) { this.value = value; }
    read(): T { return this.value; }
}

const number = new Box<number>(7);
const text = new Box<string>("word");
console.log(number.read(), text.read());

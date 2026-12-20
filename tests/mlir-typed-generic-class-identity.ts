class Box<T> {
    private value!: T;
    constructor(value: T) { this.value = value; }
    get(): T { return this.value; }
}

const instance = new Box<number>(42);
const constructorAlias = Box;
console.log(instance instanceof constructorAlias, instance.get());

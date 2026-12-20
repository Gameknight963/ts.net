class GuardedBox {
    value!: number;

    constructor(value: number) {
        if (!(this instanceof GuardedBox)) return new GuardedBox(value);
        this.value = value;
    }

    read(): number { return this.value; }
}

console.log(new GuardedBox(3).read(), new GuardedBox(7).read());

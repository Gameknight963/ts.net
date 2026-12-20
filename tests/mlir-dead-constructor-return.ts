class Box {
    value!: number;

    constructor(value: number) {
        if (false) return new Box(value + 10);
        this.value = value;
    }

    read(): number { return this.value; }
}

console.log(new Box(3).read());

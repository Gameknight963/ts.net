class Replacement {
    value!: number;

    constructor(value: number) {
        if (value > 0) return new Replacement(-value);
        this.value = value;
    }

    read(): number { return this.value; }
}

console.log(new Replacement(3).read());

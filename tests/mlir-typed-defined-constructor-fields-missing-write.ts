class MissingLater {
    private count: number;

    constructor() { this.count = 0; }
    replace(values: number[]): void { this.count = values[8]; }
    read(): number { return this.count; }
}

const missing = new MissingLater();
missing.replace([]);
console.log(missing.read());

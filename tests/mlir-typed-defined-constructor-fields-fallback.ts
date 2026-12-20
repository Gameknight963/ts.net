class ReadBeforeWrite {
    private count: number;
    private before: number | undefined;

    constructor() {
        this.before = this.read();
        this.count = 4;
    }

    read(): number { return this.count; }
    result(): number | undefined { return this.before; }
}

const early = new ReadBeforeWrite();
console.log(early.result(), early.read());

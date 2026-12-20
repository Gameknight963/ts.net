class InitializerRead {
    private before: number | undefined = this.read();
    private count: number;

    constructor() { this.count = 5; }
    read(): number { return this.count; }
    result(): number | undefined { return this.before; }
}

const initializer = new InitializerRead();
console.log(initializer.result(), initializer.read());

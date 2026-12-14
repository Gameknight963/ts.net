export {};

class Reader {
    value: number;
    constructor(value: number) { this.value = value; }

    static get rules(): { prefix: RegExp } {
        console.log("rules getter ran");
        return { prefix: /#/ };
    }

    static get count(): number {
        console.log("count getter ran");
        return 2;
    }

    static read(value: number): number {
        return new Reader(value).value;
    }
}

console.log(Reader.read(4), Reader.count, /a/.test("a"));

export {};

class Parser<Output = string> {
    render(left: string, right: string): Output {
        let result = left;
        result += right;
        return result as Output;
    }

    static parse<Output = string>(left: string, right: string): Output {
        const parser = new Parser<Output>();
        return parser.render(left, right);
    }
}

const values = new Array<string>(2);
console.log(Parser.parse(values[0], values[1]));

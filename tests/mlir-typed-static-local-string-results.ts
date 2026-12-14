export {};

class Parser<Output = string> {
    render(text: string): Output {
        let result = "";
        result += "<";
        result += text;
        result += ">";
        return result as Output;
    }

    first(values: string[]): Output {
        const result: string = values[0];
        return result as Output;
    }

    static parse<Output = string>(text: string): Output {
        const parser = new Parser<Output>();
        return parser.render(text);
    }
}

const parser = new Parser();
console.log(Parser.parse("hello"), parser.render(""));
console.log(parser.first([""]) === "", parser.first([]) === undefined);

export {};

type Token = { type: "text"; text: string; position: number } | { type: "br"; position: number };

function argument(position: number): number {
    console.log("argument", position);
    return position;
}

function initialize(position: number): number {
    console.log("initialize", position);
    return position;
}

function text(position: number): Token {
    return { type: "text", text: "word", position: initialize(position) };
}

function lineBreak(position: number): Token {
    return { type: "br", position: initialize(position) };
}

class Queue {
    private tokens: Token[];

    constructor() {
        this.tokens = [];
    }

    add(): number {
        this.tokens.push(text(argument(1)), lineBreak(argument(2)), text(argument(3)));
        return this.render(this.tokens);
    }

    render(tokens: Token[]): number {
        for (const token of tokens) {
            console.log(token.type, token.position, token.type === "text" ? token.text : "|");
        }
        return tokens.length;
    }
}

const first = new Queue();
const second = new Queue();
console.log(first.add(), first.add(), second.add());

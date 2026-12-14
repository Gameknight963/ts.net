export {};

type Options = { verbose: boolean };
let defaults: Options = { verbose: false };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    mode(): boolean { return this.options.verbose; }
}

const first = new Parser();
defaults = { verbose: true };
const second = new Parser();
console.log(first.mode(), second.mode());

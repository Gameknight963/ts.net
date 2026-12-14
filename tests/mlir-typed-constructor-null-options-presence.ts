export {};

type Options = { extension?: null };
const defaults: Options = { extension: null };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    hasExtension(): boolean { return Object.hasOwn(this.options, "extension"); }
}

console.log(new Parser().hasExtension(), new Parser({}).hasExtension(),
    new Parser({ extension: undefined }).hasExtension());

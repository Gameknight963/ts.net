export {};

type Options = { verbose: boolean };

function initialMode(): boolean {
    console.log("allocate defaults");
    return false;
}

function makeDefaults(): Options {
    return { verbose: initialMode() };
}

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    enable(): void { this.options.verbose = true; }
    mode(): boolean { return this.options.verbose; }
}

class Renderer {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    mode(): boolean { return this.options.verbose; }
}

console.log(new Parser({ verbose: true }).mode());
try {
    console.log(new Parser().mode());
} catch {
    console.log("defaults TDZ");
}

let defaults: Options = makeDefaults();
const parser = new Parser();
const renderer = new Renderer();
const separate = new Renderer(makeDefaults());
console.log(parser.mode(), renderer.mode(), separate.mode());
parser.enable();
console.log(parser.mode(), renderer.mode(), separate.mode(), defaults.verbose);

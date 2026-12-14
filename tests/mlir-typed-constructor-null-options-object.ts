export {};

type Extension = { render: string };
type Options = { extension: Extension | null };
const defaults: Options = { extension: null };

class Parser {
    private options: Options;
    constructor(options?: Options) {
        this.options = options || defaults;
    }
    install(): void { this.options.extension = { render: "installed" }; }
    check(): void { console.log(this.options.extension?.render ?? "empty"); }
}

const parser = new Parser();
parser.check();
parser.install();
parser.check();

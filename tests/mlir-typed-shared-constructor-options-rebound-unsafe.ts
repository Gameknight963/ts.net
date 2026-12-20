export {};

type Options = { verbose: boolean };
let defaults: Options = { verbose: false };

class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    mode(): boolean { return this.options.verbose; }
}

const replacement: any = { other: true };
function changeDefaults(next: Options): void { defaults = next; }
changeDefaults({ verbose: true });
changeDefaults(replacement);
console.log(new Parser().mode());

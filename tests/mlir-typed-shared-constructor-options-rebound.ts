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
function changeDefaults(newDefaults: Options): void { defaults = newDefaults; }
changeDefaults({ verbose: false });
const third = new Parser();
console.log(first.mode(), second.mode(), third.mode());

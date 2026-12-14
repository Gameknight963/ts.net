export {};

type Options = { enabled: boolean; extension?: null };

function makeDefaults(): Options {
    return { enabled: false, extension: null };
}

const defaults: Options = makeDefaults();

class Parser {
    private options: Options;
    constructor(options?: Options) {
        this.options = options || defaults;
    }
    reset(): void { this.options.extension = null; }
    clear(): void { this.options.extension = undefined; }
    check(): void {
        console.log(this.options.enabled, null === this.options.extension,
            this.options.extension === undefined, typeof this.options.extension);
    }
}

new Parser().check();
new Parser({ enabled: true, extension: null }).check();
new Parser({ enabled: true, extension: void console.log("evaluate undefined") }).check();
const omitted = new Parser({ enabled: true });
omitted.check();
omitted.reset();
omitted.check();
omitted.clear();
omitted.check();

export {};

type Options = { enabled: boolean; extension: null };

function makeDefaults(): Options {
    return { enabled: false, extension: null };
}

const defaults: Options = makeDefaults();

class Parser {
    private options: Options;
    constructor(options?: Options) {
        this.options = options || defaults;
        this.options.extension = null;
    }
    check(): void {
        console.log(this.options.enabled, null === this.options.extension,
            this.options.extension === undefined, typeof this.options.extension);
    }
}

new Parser().check();
new Parser({ enabled: true, extension: null }).check();

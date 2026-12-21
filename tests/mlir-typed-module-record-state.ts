type Options = { enabled: boolean; label: string };

let defaults: Options = { enabled: true, label: "initial" };

class Reader {
    options: Options;

    constructor(options?: Options) {
        this.options = options || defaults;
    }

    read(): string {
        return this.options.label + (this.options.enabled ? "!" : "?");
    }
}

const first = new Reader();
defaults.label = "mutated";
const second = new Reader();
const custom = new Reader({ enabled: false, label: "given" });
defaults = { enabled: false, label: "replacement" };
const third = new Reader();

console.log(first.read(), second.read(), custom.read(), third.read());

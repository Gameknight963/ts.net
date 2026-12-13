interface PrintOptions { label?: string; }

function printNow(options: PrintOptions = {}): void {
    console.log("root", options.label ?? "default");
}

class LocalOptionsPrinter {
    before(options: PrintOptions): void {
        console.log("sync", options.label ?? "default");
    }

    later(options: PrintOptions): void {
        setTimeout(() => { console.log("timer", options.label ?? "default"); }, 0);
    }

    run(): void {
        const options: PrintOptions = {};
        printNow(options);
        this.before(options);
        this.later(options);
    }
}

new LocalOptionsPrinter().run();

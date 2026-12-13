interface PrintOptions { label?: string; }

class LocalOptionsPrinter {
    before(options: PrintOptions): void {
        console.log("sync", options.label ?? "default");
    }

    later(options: PrintOptions): void {
        setTimeout(() => { console.log("timer", options.label ?? "default"); }, 0);
    }

    run(): void {
        const options: PrintOptions = {};
        this.before(options);
        this.later(options);
        options.label = "changed";
    }
}

new LocalOptionsPrinter().run();

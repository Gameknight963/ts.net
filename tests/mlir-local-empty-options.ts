interface PrintOptions { label?: string; }
interface EmptyOptions { value?: number; }

function printNow(options: PrintOptions = {}): void {
    console.log("root", options.label ?? "default");
}

function isPrototypeName(key: string): boolean {
    return key === "__proto__";
}

function readEmpty(options: EmptyOptions = {}): number {
    return options.value ?? 1;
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
console.log("prototype name", isPrototypeName("count"));
console.log("empty options", readEmpty());

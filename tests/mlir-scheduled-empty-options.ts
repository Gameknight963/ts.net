interface DeferredPrintOptions { label?: string; }

function printDeferredOptions(options: DeferredPrintOptions): void {
    console.log(options.label ?? "default");
}

class DeferredPrinter {
    print(options: DeferredPrintOptions): void {
        if ("label" in options) console.log("supplied");
        printDeferredOptions(options);
    }

    schedule(options: DeferredPrintOptions = {}): void {
        const work = (): void => { this.print(options); };
        setTimeout(() => { work(); }, 0);
    }

    scheduleMicrotask(options: DeferredPrintOptions): void {
        queueMicrotask(() => { printDeferredOptions(options); });
    }
}

const printer = new DeferredPrinter();
printer.schedule();
printer.schedule({});
printer.scheduleMicrotask({});
console.log("scheduled");

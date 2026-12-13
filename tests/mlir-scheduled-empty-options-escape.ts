interface DeferredPrintOptions { label?: string; }

class DeferredPrinter {
    print(options: DeferredPrintOptions): void {
        console.log(options.label ?? "default");
    }

    schedule(options: DeferredPrintOptions): () => DeferredPrintOptions {
        const work = (): void => { this.print(options); };
        setTimeout(() => { work(); }, 0);
        return () => options;
    }
}

const printer = new DeferredPrinter();
const read = printer.schedule({ label: "custom" });
const readEmpty = printer.schedule({});
console.log(read() === read(), read() === readEmpty());

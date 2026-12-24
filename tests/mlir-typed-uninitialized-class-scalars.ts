class DeferredValues {
    value!: number;
    enabled!: boolean;
    label!: string;
    generation = 0;

    constructor() {
        this.generation = 1;
    }

    finish(shouldFinish: boolean): void {
        if (shouldFinish) {
            this.value = 12;
            this.enabled = true;
            this.label = "ready";
        }
    }

    nextValue(): number {
        return this.value + 1;
    }
}

const result = new DeferredValues();
console.log(result.value === undefined, result.enabled === undefined, result.label === undefined);
console.log(Number.isNaN(result.nextValue()));
result.finish(false);
console.log(result.value === undefined, result.enabled === undefined, result.label === undefined);
result.finish(true);
console.log(result.value, result.enabled, result.label === "ready");

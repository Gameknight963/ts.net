let fallbackCalls = 0;

class CallbackPicker {
    private compare!: (a: number, b: number) => boolean;

    constructor(compare: (a: number, b: number) => boolean) {
        this.compare = compare || (fallbackCalls++ as any);
    }

    first(a: number, b: number): boolean { return this.compare(a, b); }
}

const picker = new CallbackPicker((a: number, b: number): boolean => a > b);
console.log(picker.first(5, 2), fallbackCalls);

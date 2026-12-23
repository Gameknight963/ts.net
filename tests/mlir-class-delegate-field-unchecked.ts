type Handler = (value: number) => number;

class Entry {
    ondata!: Handler;
    push(value: number): number { return this.ondata(value); }
}

try {
    new Entry().push(3);
} catch (error) {
    console.log(error instanceof TypeError);
}
export {};
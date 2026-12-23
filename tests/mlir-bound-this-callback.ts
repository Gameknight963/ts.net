type Handler = (value: number) => void;

function runAfter(callback: Handler, before: () => void): void {
    before();
    callback(3);
}

class Counter {
    value: number = 0;

    runAfter(): void {
        runAfter(
            (value: number): void => { this.value += value; },
            (): void => { this.value = 20; }
        );
    }

}

const first = new Counter();
first.runAfter();
console.log(first.value);

const second = new Counter();
second.runAfter();
console.log(second.value);
console.log(first.value);

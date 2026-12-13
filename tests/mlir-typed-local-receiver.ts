export {};

class Counter {
    value = 2;

    read(): number { return this.value; }

    advance(change: number): number {
        let total = 0;
        const step = (amount: number): number => {
            this.value += amount;
            total += this.read();
            return total;
        };
        const twice = (): number => {
            step(change);
            return step(change + 1);
        };
        return twice();
    }
}

const first = new Counter(), second = new Counter();
console.log(first.advance(3), first.read(), second.read());
console.log(second.advance(1), second.read(), first.advance(2), first.read());

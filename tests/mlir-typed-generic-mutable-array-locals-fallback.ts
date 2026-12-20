class Choice<T> {
    private values: T[] = [];
    set(value: T): void { this.values[0] = value; }
    choose(fallback: any): T | undefined {
        let best = this.values[0];
        best = fallback;
        return best;
    }
}
const choice = new Choice<number>();
choice.set(5);
console.log(choice.choose(7));

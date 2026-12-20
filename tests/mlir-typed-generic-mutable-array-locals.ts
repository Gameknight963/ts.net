class NumberChoice<T> {
    private values: T[] = [];
    set(index: number, value: T): void { this.values[index] = value; }
    choose(left: number, right: number, useRight: boolean): T | undefined {
        let best = this.values[left];
        if (useRight) best = this.values[right];
        return best;
    }
}

const numbers = new NumberChoice<number>();
numbers.set(0, 5);
numbers.set(2, 9);
console.log(numbers.choose(0, 2, false), numbers.choose(0, 2, true));
console.log(numbers.choose(0, 1, true));

class WordChoice<T> {
    private values: T[] = [];
    set(index: number, value: T): void { this.values[index] = value; }
    choose(left: number, right: number, useRight: boolean): T | undefined {
        let best = this.values[left];
        if (useRight) best = this.values[right];
        return best;
    }
}
const words = new WordChoice<string>();
words.set(0, "first");
words.set(2, "third");
console.log(words.choose(0, 2, false), words.choose(0, 2, true));
console.log(words.choose(0, 1, true));

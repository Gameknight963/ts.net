class NumberBag<T> {
    private values: T[] = [];
    private count: number = 0;

    replace(values: T[]): void {
        this.values = values;
        this.count = values.length;
    }

    first(): T | undefined { return this.values[0]; }
    length(): number { return this.count; }
}

class StringBag<T> {
    private values: T[] = [];
    replace(values: T[]): void { this.values = values; }
    first(): T | undefined { return this.values[0]; }
}

const numbers: number[] = [3, 1];
const numberBag = new NumberBag<number>();
numberBag.replace(numbers);
numbers[0] = 7;
console.log(numberBag.first(), numberBag.length());
numberBag.replace([]);
console.log(typeof numberBag.first(), numberBag.length());

const strings: string[] = ["old"];
const stringBag = new StringBag<string>();
stringBag.replace(strings);
strings[0] = "new";
console.log(stringBag.first());
stringBag.replace([]);
console.log(typeof stringBag.first());

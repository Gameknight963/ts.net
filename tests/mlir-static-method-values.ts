class Picker {
    static choose(value: number): number {
        return value + 1;
    }

    callback: (value: number) => number;

    constructor() {
        this.callback = Picker.choose;
    }

    invoke(value: number): number {
        return this.callback(value);
    }
}

console.log(new Picker().invoke(4));
const choose: (value: number) => number = Picker.choose;
console.log(choose(8));
const sameChoose: (value: number) => number = Picker.choose;
console.log(sameChoose(12));

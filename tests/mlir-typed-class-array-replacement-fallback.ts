class Bag {
    values: number[] = [];
    replace(other: Bag): void { this.values = other.values; }
}

const first = new Bag();
const second = new Bag();
first.values.push(3);
second.replace(first);
first.values[0] = 7;
console.log(second.values[0]);

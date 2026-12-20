class NumberBag {
    values: number[] = [];
    add(value: number): void { this.values.push(value); }
    replace(index: number, value: number): void { this.values[index] = value; }
    read(index: number): number { return this.values[index]; }
}

class TextBag {
    values: string[] = [];
    add(value: string): void { this.values.push(value); }
    read(index: number): string { return this.values[index]; }
}

class GenericBag<T> {
    values: T[] = [];
    add(value: T): void { this.values.push(value); }
    get(index: number): T | undefined { return this.values[index]; }
    size(): number { return this.values.length; }
}

class GenericWords<T> {
    values: T[] = [];
    add(value: T): void { this.values.push(value); }
    get(index: number): T | undefined { return this.values[index]; }
}

const first = new NumberBag();
const second = new NumberBag();
first.add(42);
first.replace(0, 7);
first.values.push(9);
first.replace(4, 11);
second.add(3);
const text = new TextBag();
text.add("hello");
const generic = new GenericBag<number>();
generic.add(5);
const words = new GenericWords<string>();
words.add("world");
console.log(first.read(0), first.read(1), first.read(4), second.read(0), first.values.length,
    typeof first.values[2], text.read(0), generic.size(), generic.get(0), typeof generic.get(1),
    words.get(0), typeof words.get(1));

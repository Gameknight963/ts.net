class Bag<T> { values: T[] = []; }
const numbers = new Bag<number>();
const words = new Bag<string>();
numbers.values.push(1);
words.values.push("a");
console.log(numbers.values[0], words.values[0]);

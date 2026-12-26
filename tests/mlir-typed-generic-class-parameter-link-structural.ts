export {};

class Point {
    value: number = 1;
}

class Box<T> {
    value!: T;

    constructor(value: T) {
        this.value = value;
    }
}

const box = new Box<Point>({ value: 2 });
console.log(box.value.value);

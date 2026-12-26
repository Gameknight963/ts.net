export {};

class Point {
    value: number = 1;
}

class OtherPoint {
    value: number = 2;
}

class Box<T> {
    value!: T;

    constructor(value: T) {
        this.value = value;
    }
}

const box = new Box<Point>(new OtherPoint());
console.log(box.value.value);

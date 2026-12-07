export {};

function argument(value: number): number {
    console.log(value);
    return value;
}

function early(): number {
    return new Point(argument(99)).value;
}

try {
    early();
} catch {
    console.log("class not initialized");
}

class Point {
    value = 0;
    name = "point";

    constructor(value: number) {
        this.value = value;
    }

    read(offset: number): number {
        return this.value + offset;
    }
}

function work(): number {
    const first = new Point(4);
    const points: Point[] = [first];
    console.log(points.push(new Point(argument(points.length)), new Point(argument(points.length))));
    console.log(first.name);
    console.log(points[-0].value + points[1].value + points[2].read(10));

    const missing: number[] = [];
    points.push(new Point(missing[0]));
    console.log(typeof points[3].value);
    try {
        points[1.5].read(argument(99));
    } catch {
        console.log("fractional key");
    }
    try {
        points[0 / 0].read(argument(99));
    } catch {
        console.log("not a number");
    }
    try {
        points[missing[0]].read(argument(99));
    } catch {
        console.log("undefined key");
    }
    try {
        points[points.length].read(argument(99));
    } catch {
        console.log("outside the array");
    }
    return points.length;
}

work();

function fill(): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point(argument(points.length)));
    return points[0].value + points[1].value + points[2].value;
}

console.log(fill());

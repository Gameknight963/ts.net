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

class PackedPoint {
    value = 0;
    name = "item";
    enabled = true;
    constructor(value: number) { this.value = value; }
}

function packedConstruction(): number {
    const values: PackedPoint[] = [];
    for (let i = 0; i < 16; i++) values.push(new PackedPoint(i));
    let sum = 0;
    for (let i = 0; i < values.length; i++)
        sum += values[i].value + values[i].name.length + (values[i].enabled ? 1 : 0);
    return sum;
}

console.log("packed construction", packedConstruction());

class IntegralPoint {
    coordinate = 0;
    constructor(value: number) { this.coordinate = value; }
}

class ReassignedPoint {
    coordinate = 0;
    constructor(value: number) { this.coordinate = value; }
}

function fieldStorage(): number {
    const points: IntegralPoint[] = [new IntegralPoint(-0)];
    for (let i = 0; i < 3; i++) points.push(new IntegralPoint(i * 2));
    console.log(1 / points[0].coordinate);
    console.log(points[1].coordinate + points[2].coordinate + points[3].coordinate);

    const missing: number[] = [];
    for (let i = 0; i < 1; i++) {
        i = missing[0];
        console.log(typeof new ReassignedPoint(i).coordinate);
    }
    return points.length;
}

console.log(fieldStorage());

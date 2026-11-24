export {};
class Point {
    value = 0;
    name = 'item';
    enabled = true;
    constructor(value: number) { this.value = value; }
}
function work(): number {
    const points: Point[] = [];
    for (let i = 0; i < 100000; i++) points.push(new Point(i));
    let sum = 0;
    for (let i = 0; i < points.length; i++)
        sum += points[i].value + points[i].name.length + (points[i].enabled ? 1 : 0);
    return sum;
}
console.log(work());

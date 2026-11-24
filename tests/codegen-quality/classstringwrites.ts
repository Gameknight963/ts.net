export {};
class Point {
    value = 0;
    name = 'item';
    enabled = true;
    constructor(value: number) {this.value = value;}
}
const points: Point[] = [];
for (let i = 0; i < 100000; i++) points.push(new Point(i));
export function storedPoints(): Point[] {return points;}
function work(): number {
    for (let i = 0; i < points.length; i++) points[i].name = 'changed';
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].name.length;
    return sum;
}
console.log(work());

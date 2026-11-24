export {};
class Point {
    value = 0; name = 'item'; enabled = true;
    constructor(value: number = 7) {this.value = value;}
}
function packed(count: number): number {
    const points: Point[] = [];
    for (let i = 0; i < count; i++) points.push(new Point(i * 2 - 1));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value + points[i].name.length + (points[i].enabled ? 1 : 0);
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function defaults(): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
class Flags {name = 'hello'; enabled = false;}
class Triple {
    value: number; name: string; enabled: boolean;
    constructor(value: number, name: string, enabled: boolean) {
        this.value = value; this.name = name; this.enabled = enabled;
    }
}
function assignedFields(): number {
    const points: Triple[] = [];
    for (let i = 0; i < 4; i++) points.push(new Triple(i, 'abc', false));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value + points[i].name.length + (points[i].enabled ? 1 : 0);
    return sum;
}
function flags(): number {
    const points: Flags[] = [];
    for (let i = 0; i < 4; i++) points.push(new Flags());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].name.length + (points[i].enabled ? 1 : 0);
    return sum;
}
function nullable(value: number): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point(value));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
class Required {value = 0; constructor(value: number) {this.value = value;}}
function unknownInput(value: number): number {
    const points: Required[] = [];
    for (let i = 0; i < 3; i++) points.push(new Required(value));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function nonfinite(): number {
    const points: Required[] = [];
    for (let i = 0; i < 3; i++) points.push(new Required(i / 0));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function factory(): number {
    class Local {value = 3;}
    const points: Local[] = [];
    for (let i = 0; i < 3; i++) points.push(new Local());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function escapedElement(): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point(i));
    const first = points[0];
    first.value = 10;
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function partialLength(): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point(points.length));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function escaped(): number {
    const points: Point[] = [];
    for (let i = 0; i < 4; i++) points.push(new Point(i));
    const alias = points;
    alias[0].value = 20;
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function identity(): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point(i));
    console.log('identity', points[0] === points[1], points[0] instanceof Point);
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function mutation(): number {
    const points: Point[] = [];
    for (let i = 0; i < 3; i++) points.push(new Point(i));
    delete (points[0] as any).value;
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function conditional(make: boolean): number {
    const points: Point[] = [];
    if (make) for (let i = 0; i < 3; i++) points.push(new Point(i));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
let effects = 0;
class Effectful {value = ++effects;}
function effectful(): number {
    const points: Effectful[] = [];
    for (let i = 0; i < 3; i++) points.push(new Effectful());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
function late(): number {
    const points: Late[] = [];
    for (let i = 0; i < 0; i++) points.push(new Late());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
for (const count of [0, -1, 1, 3, 3.25, NaN]) console.log('packed', count, packed(count));
console.log('defaults', defaults(), flags());
console.log('assigned fields', assignedFields());
console.log('nullable', nullable(2), nullable(undefined as any));
console.log('unknown', unknownInput(2), unknownInput(undefined as any), nonfinite());
console.log('factory', factory(), factory());
console.log('escaping and partial', escapedElement(), partialLength());
console.log('fallbacks', escaped(), identity(), mutation(), conditional(false), conditional(true));
console.log('effects', effectful(), effects, late());
class Late {value = 1;}

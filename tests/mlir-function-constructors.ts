export {};
function Constructor(this: any, value: number): void {
    this.value = value;
    this.target = new.target;
    this.read = () => this.value;
    this.count = () => arguments.length;
}
const make: any = Constructor;
const value = new make(4);
console.log(value.value, value.target === Constructor, value.read.call({ value: 99 }), value.count());
console.log(value instanceof Constructor, Constructor.length);
function Alternate(this: any): void { this.alternate = true; }
const alternate = Reflect.construct(Constructor, [7, 8], Alternate);
console.log(alternate.value, alternate.target === Alternate, alternate instanceof Alternate, alternate.count());
const bound: any = Constructor.bind(null, 9);
const fromBound = new bound();
console.log(fromBound.value, fromBound.target === Constructor, fromBound instanceof Constructor);
function Replacement(this: any): any { this.discarded = true; return { replacement: 3 }; }
const replacement: any = Replacement;
console.log((new replacement()).replacement);
const target = function (this: any): any { return new.target; };
const unchecked: any = target;
console.log(typeof unchecked(), (new unchecked()) === target);
function capturedTarget() { return () => new.target; }
const targetConstructor: any = capturedTarget;
const captured = new targetConstructor();
console.log(captured() === capturedTarget, typeof capturedTarget()());
const alternateCaptured = Reflect.construct(capturedTarget, [], Alternate);
console.log(alternateCaptured() === Alternate);

export {};

const pattern = /yes/;
console.log(pattern.test("yes"));
const original = RegExp.prototype.exec;
RegExp.prototype.exec = function(_text: string): RegExpExecArray | null { return null; };
console.log(pattern.test("yes"));
RegExp.prototype.exec = original;
console.log(pattern.test("yes"));

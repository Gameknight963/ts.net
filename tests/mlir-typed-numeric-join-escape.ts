export {};

const values: number[] = new Array<number>(3);
values[0] = 1;
values[2] = 3;
Array.prototype[1] = 9;
console.log(values.join("|"));
String.prototype.charCodeAt = (): number => 42;
console.log("abc".charCodeAt(0));
delete Array.prototype[1];
Array.prototype.join = (): string => "replacement";
console.log(values.join("|"));

export {};
const mixed: (RegExp | null)[] = [/a/, null];
mixed[3] = /b/;
console.log(mixed[0]!.test("a"), mixed[1] === null, mixed[2] === undefined);
console.log(mixed[3]!.test("b"), mixed.length);

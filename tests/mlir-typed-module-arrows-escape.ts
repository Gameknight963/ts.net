export {};

const matches = (pattern: RegExp): boolean => pattern.test("list");
const exposed = matches;
console.log(matches(new RegExp("^list")), exposed(new RegExp("^other")));

const values: [number, number] = [4, 7];
console.log(((left: number, right: number): number => left - right)(...values));

export {};

const matches = (pattern: RegExp): boolean => pattern.test("list");
const exposed = matches;
console.log(matches(new RegExp("^list")), exposed(new RegExp("^other")));

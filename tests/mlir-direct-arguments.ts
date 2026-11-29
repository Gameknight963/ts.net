export {};
function count(...values: unknown[]): number { return arguments.length; }
console.log(count(), count(1, 2), count(...[3, 4, 5]));

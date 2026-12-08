export {};
const cache: RegExp[] = [/a/];
console.log("undefined".replace(cache[1], "missing"));

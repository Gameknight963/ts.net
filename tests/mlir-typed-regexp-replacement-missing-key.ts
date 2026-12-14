export {};

const lookup: Record<string, string> = { a: "A" };
const translate = (key: string): string => lookup[key];
console.log("a".replace(/a/g, translate));
console.log("z".replace(/z/g, translate));
console.log("az".replace(/a(?=z)./g, translate));

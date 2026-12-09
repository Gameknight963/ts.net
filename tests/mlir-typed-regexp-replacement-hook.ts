export {};

const regex = /a/g;
console.log("aba".replace(regex, "!"));
regex.exec = (): null => null;
console.log("aba".replace(regex, "!"));
const replacement = (text: string): string => text.toUpperCase();
console.log("aba".replace(regex, replacement), "aba".replace("a", replacement));

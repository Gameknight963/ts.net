export {};

const regex = /a/g;
console.log("aba".replace(regex, "!"));
regex.exec = (): null => null;
console.log("aba".replace(regex, "!"));

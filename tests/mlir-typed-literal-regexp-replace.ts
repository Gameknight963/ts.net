export {};

console.log("a&b <c>".replace(/&/g, "&amp;").replace(/</g, "&lt;"));
console.log("a.b.c".replace(/\./g, "!"));
console.log("ababa".replace(/ab|a/g, "X"));
console.log("ababa".replace(/a|ab/g, "X"));
console.log("none".replace(/&/g, "&amp;"));

const reusable = /a/g;
reusable.lastIndex = 99;
console.log("aba".replace(reusable, "x"), reusable.lastIndex);

console.log("aba".replace(/a/g, "$&x"));
console.log("aba".replace(/a/i, "x"));
console.log("aba".replace(/a/gu, "x"));
console.log("aba".replace(/(a)/g, "$1x"));

const constructed = new RegExp("a", "g");
constructed.lastIndex = 4;
console.log("aba".replace(constructed, "x"), constructed.lastIndex);
console.log("aba".replace(new RegExp("a", "g"), "x"));

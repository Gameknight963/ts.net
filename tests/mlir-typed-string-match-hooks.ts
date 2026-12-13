export {};

const regex = /a/;
const match = String.prototype.match;
const symbolMatch = RegExp.prototype[Symbol.match];
const exec = regex.exec;

String.prototype.match = () => ["string"];
console.log("a".match(regex)?.[0]);
String.prototype.match = match;

RegExp.prototype[Symbol.match] = () => ["symbol"];
console.log("a".match(regex)?.[0]);
RegExp.prototype[Symbol.match] = symbolMatch;

regex.exec = () => null;
console.log("a".match(regex)?.[0]);
regex.exec = exec;
console.log("a".match(regex)?.[0]);

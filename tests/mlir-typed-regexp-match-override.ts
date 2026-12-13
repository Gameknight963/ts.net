export {};

function beginsWithA(text: string): boolean {
    return !text.match(/^a/);
}

const original = RegExp.prototype[Symbol.match];
try {
    RegExp.prototype[Symbol.match] = () => null;
    console.log(beginsWithA("abc"));
} finally {
    RegExp.prototype[Symbol.match] = original;
}
console.log(beginsWithA("abc"));

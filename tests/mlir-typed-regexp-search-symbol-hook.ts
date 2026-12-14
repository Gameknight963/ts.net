export {};

const pattern = /a/;
const search = RegExp.prototype[Symbol.search];
try {
    RegExp.prototype[Symbol.search] = () => 42;
    console.log("ba".search(pattern));
} finally {
    RegExp.prototype[Symbol.search] = search;
}

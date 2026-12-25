export {};

TypeError.prototype.name = "ChangedTypeError";
const error = new TypeError("message");
console.log(error.name, error.message, error instanceof Error, error instanceof TypeError);

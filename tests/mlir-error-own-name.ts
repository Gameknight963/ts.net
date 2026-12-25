export {};

const error = new TypeError("message");
error.name = "OwnTypeError";
console.log(error.name, error.message, error instanceof Error, error instanceof TypeError);

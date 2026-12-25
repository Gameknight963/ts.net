export {};

const Constructor = TypeError;
const error = new Constructor("message");
console.log(error.name, error.message, error instanceof Error, error instanceof TypeError);

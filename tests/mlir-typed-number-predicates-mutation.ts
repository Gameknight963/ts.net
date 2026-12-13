export {};

const originalIsInteger = Number.isInteger;
try {
    Number.isInteger = (): boolean => true;
    console.log(Number.isInteger(0.5));
} finally {
    Number.isInteger = originalIsInteger;
}
console.log(Number.isInteger(0.5));

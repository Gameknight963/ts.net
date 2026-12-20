export {};

const resized: string[] = ["x", "y"];
resized.length = 1;
console.log(resized.length, resized[1]);

const aliased: string[] = ["first"];
const alias: string[] = aliased;
alias[0] = "changed";
console.log(aliased[0]);

const bounded: string[] = ["only"];
console.log(bounded[9]);

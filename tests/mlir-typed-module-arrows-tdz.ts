export {};

function argument(): number {
    console.log("argument");
    return 1;
}
function use(): number {
    return increment(argument());
}
console.log(use());
const increment = (value: number): number => value + 1;

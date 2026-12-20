class Bag { values: number[] = []; }
const bag = new Bag();
const alias: number[] = bag.values;
alias.push(42);
console.log(alias === bag.values, bag.values[0]);

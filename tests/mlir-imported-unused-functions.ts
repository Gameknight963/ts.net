import { calculate as run, calculateSnapshot } from "./imported-functions/barrel.js";
import { counterFrom } from "./imported-functions/library.js";

console.log(run(5));
console.log(calculateSnapshot(8));
const counter = counterFrom(4);
console.log(counter.read(), counter.read());

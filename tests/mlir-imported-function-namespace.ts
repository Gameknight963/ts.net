import * as library from "./imported-functions/library.js";

console.log(Object.keys(library).sort().join(","));
console.log(library.dormantFunction());
console.log(new library.DormantReader().read());

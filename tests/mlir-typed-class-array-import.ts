import { append, getEntries } from "./mlir-typed-class-array-source";

const held = getEntries();
held[0].label = "changed";
console.log(append(), held.length, getEntries()[0].label, getEntries()[1].label);

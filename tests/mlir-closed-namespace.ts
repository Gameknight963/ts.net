import { current, next } from "./mlir-closed-namespace/first.js";
import { alternate } from "./mlir-closed-namespace/second.js";

console.log(next(), next(), next({ score: 30 }), current(), alternate());

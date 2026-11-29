import { next } from "./mlir-module-values.js";
console.log(next);
void import("./mlir-module-values.js").then(module => {
    if (module.next !== next) throw new Error("Module function identity changed");
});

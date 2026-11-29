import * as values from "./mlir-module-values.js";
import { next, value } from "./mlir-module-values.js";
console.log(values.snapshot, values.before, next(), value);
console.log(values.readers[0](), values.readers[1](), values.readers[0](), value);
const first = values.local(30), second = values.local(40);
console.log(first(), second(), first(), value);
const loaded = await import("./mlir-module-values.js");
console.log(loaded === values, loaded.next === next, loaded.next(), value);

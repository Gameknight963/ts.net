import { Renderer as Formatter } from "./mlir-typed-imported-class-methods-source.js";

const formatter = new Formatter(10);
formatter.offset = 30;
console.log(Reflect.get(formatter, "hidden").call(formatter));
console.log(formatter.render(3));

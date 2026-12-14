import { Renderer as Formatter } from "./mlir-typed-imported-class-methods-source.js";

const formatter = new Formatter(10);
formatter.offset = 30;
console.log(formatter.render(1), new Formatter(20).render(2));

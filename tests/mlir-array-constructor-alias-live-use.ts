import { constructorValue } from "./mlir-array-constructor-alias-live-use-lib";

console.log(new (constructorValue())(3).length);

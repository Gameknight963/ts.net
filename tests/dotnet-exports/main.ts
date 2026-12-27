import type { int as Int32 } from "dotnet";
import "./defaults";
import "./enums";
import "./interfaces";
import "./classes";
import "./constants";
import "./vectors";
import "./references";
import "./ref-methods";
import "./wide-integers";
import { add, identity, mixed, multiply, quotient, remainder, second } from "./math";

/** @dotnet MyLib.Numbers */
export function select(value: number): number { return value + 20; }

/** @dotnet MyLib.Numbers extension */
export function plus(value: Int32, amount: Int32): Int32 { return value + amount; }

/** @dotnet MyLib.Numbers extension */
export function keep<T>(value: T): T { return value; }

/** @dotnet */
export function twice(a: Int32): Int32 { return add(a, a); }

const limit: Int32 = 2147483647;
const one: Int32 = 1;
const ordinary: number = 1;
const result: number = limit + one;
console.log(result);
console.log(limit + ordinary);
console.log(multiply(limit, limit));
console.log(quotient(-17, 5));
console.log(remainder(-17, 5));
console.log(mixed(limit, 0.5));
console.log(identity("hello"));
console.log(second(1, false));

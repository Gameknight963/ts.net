import type { Ref, int } from "dotnet";
import { References } from "dotnet:Example";
import { References as Exported } from "dotnet:Config";

const value: Ref<int> = { value: 4 };
const other: Ref<int> = { value: 1 };
console.log(References.Change(value, value), value.value);
console.log(References.Change(value, other), value.value, other.value);
console.log(Exported.forward(value), value.value);
const amount: Ref<number> = { value: 1.25 };
const flag: Ref<boolean> = { value: false };
const text: Ref<string> = { value: "ok" };
References.Update(amount, flag, text);
console.log(amount.value, flag.value, text.value);
Exported.update(amount, flag, text);
console.log(amount.value, flag.value, text.value);

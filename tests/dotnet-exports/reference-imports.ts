import "./ref-method-imports";
import type { In, Ref, int, uint, Vector } from "dotnet";
import { References, Meter, Vectors, Access } from "dotnet:Example";
import { References as Exported } from "dotnet:Config";

const value: Ref<int> = { value: 4 };
const other: Ref<int> = { value: 1 };
console.log(References.Change(value, value), value.value);
console.log(References.Change(value, other), value.value, other.value);
console.log(Exported.forward(value), value.value);
References.Double(value, other);
console.log(value.value, other.value);
Exported.relay(other, value);
console.log(value.value, other.value);
const amount: Ref<number> = { value: 1.25 };
const flag: Ref<boolean> = { value: false };
const text: Ref<string> = { value: "ok" };
References.Update(amount, flag, text);
console.log(amount.value, flag.value, text.value);
const meter: Ref<Meter> = { value: new Meter() };
const access: Ref<Access> = { value: Access.Read };
const row: Ref<Vector<int>> = { value: Vectors.Numbers() };
const originalLength: number = row.value.length;
References.Replace(meter, access, row);
console.log(meter.value.Value, access.value === Access.All, row.value[0] === originalLength);
const high: Ref<uint> = { value: 4294967295 };
console.log(References.Exchange<uint>(high, 3), Exported.exchange<uint>(high, 4), high.value);
Exported.update(amount, flag, text);
console.log(amount.value, flag.value, text.value);
const selected: Ref<int> = Exported.pick<int>(value, other, false);
/** @dotnet Example.Relay */
export function forwardAlias(source: Ref<int>): Ref<int> {
    return References.Identity<int>(source);
}
const copy: Ref<int> = selected;
const alias: Ref<int> = forwardAlias(copy);
const view: In<int> = Exported.view(other);
alias.value = 123;
console.log(other.value, view.value);
const slot: Ref<int> = References.Slot;
const current: In<int> = References.Current;
slot.value = 17;
References.Slot.value++;
console.log(slot.value, current.value);

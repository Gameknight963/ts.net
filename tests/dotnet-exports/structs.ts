import type { Ref, In, Vector, int } from "dotnet";
import { op_ExplicitToSystem_Int32 } from "dotnet:Example.Money";
import { Receipt, Money, Device, Reading, Dimensions, MeterValue, Library } from "dotnet:Example";

/** @dotnet Config.Meters */
export function combine(a: Money, b: Money): Money {
    return Money.op_Addition(a, b);
}

/** @dotnet Config.Meters */
export function checkedSum(a: Money, b: Money): Money {
    return Money.op_CheckedAddition(a, b);
}

/** @dotnet Config.Meters */
export function convert(): boolean {
    const value: Money = Money.op_Implicit(7);
    return op_ExplicitToSystem_Int32(value) === 7 && Money.op_ExplicitToInt32(value) === -1 &&
        Money.op_ExplicitToUInt32(value) === 7 && Money.op_CheckedExplicit(value) === 7 &&
        Money.op_ExplicitToAmount(value).Value === 14 && Money.op_ExplicitToExample_Amount(value).Value === 7;
}

/** @dotnet Config.Meters */
export function implicit(input: int): int {
    const value: Money = Money.op_Addition(input, 2);
    return Money.op_Addition(value, 1).Cents;
}

/** @dotnet Config.Meters */
export function order(): int {
    Receipt.Order = 0;
    const sum: int = Receipt.Read(Receipt.Next(1), Receipt.Next(3));
    return Receipt.Order + sum + Receipt.Exact(2);
}

/** @dotnet Config.Meters */
export function step(input: MeterValue, output: Ref<MeterValue>): MeterValue {
    const copy: MeterValue = input;
    copy.Increment();
    output.value.Count = copy.Value;
    output.value.Value = 7;
    output.value.Increment();
    return input;
}

/** @dotnet Config.Meters */
export function readOnly(input: In<MeterValue>): int {
    return input.value.Increment();
}

/** @dotnet Config.Meters */
export function slot(device: Device): Ref<MeterValue> {
    return device.Slot;
}

/** @dotnet Config.Meters */
export function viewSlot(device: Device): In<MeterValue> {
    return device.View;
}

/** @dotnet Config.Meters */
export function access(device: Device): int {
    device.Slot.value.Increment();
    device.GetSlot().value.Count += 2;
    const alias: Ref<MeterValue> = device.Slot;
    alias.value.Increment();
    return device.View.value.Increment();
}

/** @dotnet Config.Meters */
export function nested(items: Vector<Reading>, device: Device): int {
    let i: int = 0;
    items[i++].Meter.Increment();
    items[0].Meter.Count += 10;
    device.Current.Meter.Value = 5;
    device.Current.Meter.Increment();
    Device.Shared.Count++;
    device.Original.Increment();
    return i;
}

/** @dotnet Config.Meters */
export function outOfRange(items: Vector<MeterValue>): void {
    items[1].Increase(Device.Observe());
}

/** @dotnet Config.Meters */
export function defaults(): int {
    const empty: MeterValue = new MeterValue();
    const size: Dimensions = new Dimensions({ Width: 7 });
    return empty.Total() + size.Width + size.Height;
}

/** @dotnet Config.Meters */
export function constructed(value: int): int {
    const item: MeterValue = new MeterValue(value);
    item.Count = 2;
    item.Count++;
    item.Value += 1;
    const values: Vector<MeterValue> = MeterValue.Pair(item, new MeterValue(4));
    const other: MeterValue = values[1];
    values[0] = other;
    return item.Total() + Library.Restricted<MeterValue>(other).Value;
}

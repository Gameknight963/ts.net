import type { Ref, In, Vector, int } from "dotnet";
import { Device, Reading, Dimensions, MeterValue, Library } from "dotnet:Example";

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

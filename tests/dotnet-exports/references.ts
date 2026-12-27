import type { Ref, int } from "dotnet";

/** @dotnet Config.References */
export function change(left: Ref<int>, right: Ref<int>): int {
    left.value++;
    right.value += left.value;
    return left.value;
}

/** @dotnet Config.References */
export function forward(value: Ref<int>): int {
    return change(value, value);
}

/** @dotnet Config.References */
export function update(amount: Ref<number>, flag: Ref<boolean>, text: Ref<string>): void {
    amount.value *= 2;
    flag.value = !flag.value;
    text.value += "!";
}

/** @dotnet Config.References */
export function beforeFailure(value: Ref<int>, divisor: int): int {
    value.value = 42;
    return value.value / divisor;
}

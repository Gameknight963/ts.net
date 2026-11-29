export {};
function effect(trace: number[], value: number): number { trace.push(value); return value; }
enum Numeric { Zero, First = 3, Next, Duplicate = 3, Negative = -2 }
console.log(Numeric.Zero, Numeric.Next, Numeric[3], Numeric[-2]);
console.log(Object.keys(Numeric).join(","));
enum Text { First = "one", Second = "two" }
console.log(Text.First, Text.Second, Object.keys(Text).join(","));
enum Mixed { Text = "word", Number = 2 }
console.log(Mixed.Text, Mixed.Number, Mixed[2], Object.keys(Mixed).join(","));
enum Merged { First = 1 }
const captured = Merged;
enum Merged { Second = 4 }
console.log(captured === Merged, captured.Second, Merged[1], Merged[4]);
const trace: number[] = [];
enum Computed { First = effect(trace, 5), Second = First + 2, Third = effect(trace, 9) }
console.log(Computed.First, Computed.Second, Computed.Third, trace.join(","));
enum Intercepted {
    First = (Object.defineProperty(Intercepted, "Second", { set: trace.push.bind(trace, 100) }), 1),
    Second = 2
}
console.log(Intercepted.First, typeof Intercepted.Second, Intercepted[2], trace.join(","));
const enum Constant { First = 8, Text = "const" }
console.log(Constant.First, Constant.Text);
enum Special { "__proto__" = 1, constructor = 2, toString = 3 }
console.log(typeof Special.__proto__, Special[1], Special.constructor, Special.toString);
console.log(Object.hasOwn(Special, "__proto__"), Object.keys(Special).join(","));
enum Signed { Zero = -0, Infinite = Infinity, NotNumber = NaN }
console.log(1 / Signed.Zero, Signed[Infinity], Signed[NaN]);
function local(): number {
    enum Value { First = 2, Second }
    return Value.First + Value.Second;
}
console.log(local());

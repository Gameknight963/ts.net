export {};
function captured() {
    let text: string = "";
    return () => [text ||= "first", text &&= "next", text ??= "wrong"].join("|");
}
const next = captured(); console.log(next(), next());
let value: any;
const suffix: any = 2;
console.log(value ??= "item" + suffix, value ||= "wrong");
let missing: any = undefined;
console.log(missing &&= "wrong", missing ??= "value", missing &&= "changed");

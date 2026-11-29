export {};
function number(value: { count: number } | undefined): number | undefined { return value?.count; }
function boolean(value: { flag: boolean } | undefined): boolean | undefined { return value?.flag; }
function text(value: { text: string } | undefined): string | undefined { return value?.text; }
console.log(number({ count: 0 }), number(undefined), boolean({ flag: false }), boolean(undefined));
console.log(text({ text: "" }), text(undefined), text({ text: "hello" }));
console.log(number(undefined) ?? 7, text(undefined) ?? "missing");

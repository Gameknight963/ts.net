export {};
// @ts-expect-error Exercise a JavaScript function/var redeclaration.
function replaced(): number { return 1; }
// @ts-expect-error Exercise a JavaScript function/var redeclaration.
var replaced = (): number => 2;
console.log(replaced());

export {};
function inlineError(): Error {
    return new Error("inline location");
}
const error = inlineError();
function normalized(error: Error): string { return (error.stack ?? "").replace(/:line (\d+)/g, ":$1"); }
console.log("inline source", normalized(error).includes("stack-location-inlined.ts:3"));
function inner(): Error {
    return new Error("nested inline location");
}
function outer(): Error { return inner(); }
console.log("nested source", normalized(outer()).includes("stack-location-inlined.ts:9"));
console.log("function names", inlineError.name, inner.name, outer.name);

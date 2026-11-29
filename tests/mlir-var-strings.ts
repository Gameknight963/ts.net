export {};
function defaultParameter(value = "default"): string { var value: string; return value; }
function optionalParameter(value?: string): string | undefined { var value: string | undefined; return value; }
function changed(value = "default"): string { var value: string = value + "!"; return value; }
console.log(defaultParameter(), defaultParameter("given"));
console.log(typeof optionalParameter(), optionalParameter("given"));
console.log(changed(), changed("given"));

function identity(value: string | undefined): string | undefined { return value; }
function forward(value: string | undefined): string | undefined { return identity(value); }
function optional(value?: string): string | undefined { return value; }
function fallback(value: string | undefined): string { return value ?? "missing"; }

console.log(identity("text"));
console.log(identity(""));
console.log(identity(undefined));
console.log(forward("forwarded"));
console.log(forward(undefined));
console.log(optional("optional"));
console.log(optional(undefined));
console.log(optional());
console.log(fallback("present"));
console.log(fallback(undefined));
console.log(typeof identity(undefined));

export {};
console.log(new Date(NaN).toJSON() === null, typeof new Date(NaN).toJSON());
console.log(new Date(NaN).toJSON() ?? "fallback", new Date(NaN).toJSON() + "!");
console.log(new Date(0).toJSON().length, new Date(0).toJSON().startsWith("1970"));

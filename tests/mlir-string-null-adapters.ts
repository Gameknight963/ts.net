export {};
const bound = Date.prototype.toJSON.bind(new Date(NaN));
function show(value: string = "fallback"): void { console.log(value === null, typeof value); }
[1].map(bound).forEach(show);
class Holder { constructor(public value: string = "fallback") {} }
console.log(new Holder(new Date(NaN).toJSON()).value === null);

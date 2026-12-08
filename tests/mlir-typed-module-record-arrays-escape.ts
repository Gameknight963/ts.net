export {};

const entries: { value: number }[] = [{ value: 7 }];
function first(): number { return entries[0].value; }
console.log(first());
Object.defineProperty(entries, 0, {
    get(): { value: number } { console.log("getter"); return { value: 12 }; },
});
console.log(first());

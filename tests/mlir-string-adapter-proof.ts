export {};
function kind(value: string): string { return typeof value; }
const values: any[] = [undefined, "present"];
console.log(values.map(kind).join(","));

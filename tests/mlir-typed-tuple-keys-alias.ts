export {};

function constructorName(): string { return "constructor"; }

const files: Record<string, Uint8Array> = {};
files["original.txt"] = new Uint8Array([1]);
console.log(Object.keys(files)[0]);

const unknownObject: Record<string, any> = {};
unknownObject[constructorName()].keys = (_: object): string[] => ["replaced"];
console.log(Object.keys(files)[0]);

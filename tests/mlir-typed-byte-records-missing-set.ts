export {};

const files: Record<string, Uint8Array> = {};
files["sample.txt"] = new Uint8Array([1, 2]);
try {
    files["absent.txt"].set(new Uint8Array(0));
    console.log("unexpected success");
} catch (error) {
    console.log(error instanceof TypeError);
}
console.log(files["sample.txt"].length);

function constructorName(): string {
    return "constructor";
}

const other: Record<string, any> = {};
const objectConstructor = other[constructorName()];
objectConstructor.keys = (_value: object): string[] => ["replacement"];
console.log(Object.keys(files)[0]);

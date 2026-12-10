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

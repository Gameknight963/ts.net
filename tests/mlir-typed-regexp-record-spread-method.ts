export {};

const source = {
    marker: new RegExp("^m"),
    read: (input: string): boolean => input === "marked",
};
const copy = { ...source };
console.log(copy.marker.test("m"), copy.read("marked"));

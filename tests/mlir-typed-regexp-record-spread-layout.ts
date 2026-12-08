export {};

const source = { marker: new RegExp("^m"), revision: 1 };
const copy = { ...source, revision: "second" };
console.log(copy.marker.test("m"), source.revision === 1, copy.revision === "second");

export {};

function revision(): number {
    console.log("before spread");
    return 1;
}

const source = { marker: /^m/, revision: "second" };
// @ts-expect-error The spread intentionally replaces revision after its initializer runs.
const copy = { revision: revision(), ...source };
console.log(copy.marker.test("m"), copy.revision === "second");

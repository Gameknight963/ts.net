export {};

function make(mode: boolean) {
    if (mode) return { heading: new RegExp("^a"), extra: 1 };
    return { heading: new RegExp("^b") };
}

console.log(make(true).heading.test("a"), make(false).heading.test("b"));

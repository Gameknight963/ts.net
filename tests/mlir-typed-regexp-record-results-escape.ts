export {};

function make() {
    return { heading: new RegExp("^h") };
}

const callable = make;
console.log(make().heading.test("h"), callable().heading.test("z"));

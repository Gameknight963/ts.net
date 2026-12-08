export {};

function make(flag: boolean) {
    if (flag) return { heading: new RegExp("^h") };
}

const available = make(true);
console.log(available?.heading.test("h"), make(false) === undefined);

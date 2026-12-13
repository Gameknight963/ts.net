export {};

function entry(): [object, number] {
    console.log("evaluate entry");
    return [{}, 1];
}

const unused = new WeakMap([entry()]);
console.log("after construction");

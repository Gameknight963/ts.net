export {};

function observe(value: number): number {
    console.log("effect", value);
    return value;
}

function pick(mode: number): number {
    let current = { value: observe(1) };
    if (mode === 1) current = { value: observe(2) }, console.log("after", current.value);
    if (mode === 2) console.log("before", current.value), current = { value: observe(3) };
    return current.value;
}

console.log(pick(0), pick(1), pick(2));

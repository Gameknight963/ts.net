interface Input { x: number }

function copy(first: Input, second: Input): Input {
    return { ...first, ...second };
}

console.log(copy({ x: 1 }, { x: 2 }).x);

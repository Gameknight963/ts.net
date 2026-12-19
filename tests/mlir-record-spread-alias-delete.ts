interface Input { x?: number; y?: number }

function copy(source: Input): Input {
    const alias: Input = source;
    delete alias.x;
    return { ...source, y: 1 };
}

console.log(copy({ x: 4 }).x);

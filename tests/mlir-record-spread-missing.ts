interface Input { x: number }

function copy(value: Input | undefined): { x?: number; y: number } {
    return { ...value, y: 2 };
}

console.log(copy(undefined).x, copy({ x: 4 }).x);

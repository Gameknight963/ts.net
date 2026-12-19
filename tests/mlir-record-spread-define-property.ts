interface Input { x: number; y?: number }

function copy(source: Input): Input {
    Object.defineProperty(source, "x", { get(): number { return 5; }, enumerable: true });
    return { ...source, y: 1 };
}

console.log(copy({ x: 4 }).x);

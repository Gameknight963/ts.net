function updateParameter(seed: number): number {
    const first = add(2);
    const second = add(3);
    return first * 100 + second * 10 + seed;

    function add(delta: number): number {
        seed += delta;
        return seed;
    }
}

function shareParameter(seed: number): number {
    increment(4);
    return read();

    function increment(delta: number): void {
        seed += delta;
    }

    function read(): number {
        return seed;
    }
}

function recurseWithParameter(seed: number): number {
    return descend(3);

    function descend(depth: number): number {
        if (depth === 0) return seed;
        seed += depth;
        return descend(depth - 1);
    }
}

console.log(updateParameter(1), shareParameter(10), recurseWithParameter(1));

type Box = { value: number };

function makeReader(box: Box): () => number {
    return (): number => box.value;
}

function makeLocalReader(): () => number {
    const box = { value: 6 };
    return (): number => box.value;
}

function invoke(callback: () => number): number {
    return callback();
}

console.log(invoke(makeReader({ value: 6 })), invoke(makeLocalReader()));

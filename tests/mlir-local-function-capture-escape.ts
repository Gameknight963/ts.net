function makeReader(seed: number): () => number {
    function read(): number {
        return seed;
    }
    return read;
}

console.log(makeReader(9)());

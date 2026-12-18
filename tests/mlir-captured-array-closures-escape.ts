function makeLengthReader(values: number[]): () => number {
    return (): number => values.length;
}

const read = makeLengthReader([1, 2]);
console.log(read());

function createCursor(seed: number) {
    let position = seed;
    return {
        next: (): number => position++,
        getPosition: (): number => position
    };
}

function makeReader(seed: number): () => number {
    const cursor = createCursor(seed);
    return (): number => cursor.next() + cursor.getPosition();
}

const first = makeReader(0);
const second = makeReader(10);
console.log(first(), second(), first(), second());

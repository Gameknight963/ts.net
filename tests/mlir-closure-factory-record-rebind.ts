function makeBox(value: number) {
    return {
        read: (): number => value,
        write: (next: number): void => { value = next; }
    };
}

function readReboundBox(initial: number, replacement: number): number {
    let box = makeBox(initial);
    function makeReader(): () => number {
        return () => box.read();
    }
    const read = makeReader();
    box = makeBox(replacement);
    return read();
}

console.log(readReboundBox(7, 11));

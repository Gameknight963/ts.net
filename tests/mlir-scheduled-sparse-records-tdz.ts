interface Path {
    oldPos: number;
}

function run(index: number): void {
    const read = (): void => { console.log(paths[index].oldPos); };
    try {
        read();
    } catch (error: unknown) {
        console.log(error instanceof ReferenceError);
    }
    const paths: Path[] = [{ oldPos: -1 }];
    paths[index] = { oldPos: 4 };
    queueMicrotask(() => read());
}

run(-1);

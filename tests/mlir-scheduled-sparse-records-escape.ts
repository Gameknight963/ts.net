interface Path {
    oldPos: number;
}

function run(index: number): void {
    const paths: Path[] = [{ oldPos: -1 }];
    paths[index] = { oldPos: 4 };
    queueMicrotask(() => { console.log(Object.keys(paths).join(","), paths[index].oldPos); });
}

run(-1);

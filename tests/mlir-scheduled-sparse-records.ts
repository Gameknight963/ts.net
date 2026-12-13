interface Path {
    oldPos: number;
}

function run(index: number, oldPos: number): void {
    const read = (key: number): void => {
        const path = paths[key];
        if (path) console.log(key, path.oldPos);
        else console.log(key, "missing");
    };

    const paths: (Path | undefined)[] = [{ oldPos: -1 }];
    paths[index] = { oldPos };
    paths[9] = { oldPos: 99 };
    read(index);
    read(8);
    queueMicrotask(() => {
        read(index);
        read(9);
    });
    paths[index] = { oldPos: oldPos + 1 };
    paths[9] = undefined;
}

run(-1, 4);
run(2.5, 6);
run(-1, 10);

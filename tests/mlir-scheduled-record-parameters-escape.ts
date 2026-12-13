interface Row {
    count: number;
}

function make(count: number): Row[] {
    const rows: Row[] = [{ count }];
    return rows;
}

function run(): void {
    const done = (value: Row[]): void => {
        queueMicrotask(() => console.log(Object.keys(value).join(","), value[0].count));
    };
    done(make(3));
    setTimeout(() => { done(make(4)); }, 0);
}

run();

function scheduleMixed(initial: number): void {
    let outer: number = initial;
    setTimeout(() => {
        let inner: number = outer + 1;
        queueMicrotask(() => console.log("both", outer, inner));
        inner += 2;
    }, 0);
    outer += 10;
}
scheduleMixed(20);

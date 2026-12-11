export {};

function visitRange(visitor: { enter?: (offset: number) => void; leave?: (offset: number) => void }): number {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback ? (offset: number): void => { callback(offset); } : (): void => {};
    }
    const enter = wrap(visitor.enter);
    const leave = wrap(visitor.leave);
    try { enter(2); } catch { return 50; }
    leave(7);
    return 40;
}

function visitUntil(fail: boolean): number {
    const stop = new Object();
    let total = 0;
    try {
        const result = visitRange({
            enter: (offset: number): void => {
                total += offset;
                if (fail) throw stop;
            },
            leave: (offset: number): void => { total += offset; }
        });
        return result + total;
    } catch (error) {
        if (error !== stop) throw error;
        return -1;
    }
}

console.log(visitUntil(false), visitUntil(true));

export {};

function visitRange(visitor: { enter?: (offset: number) => void; leave?: (offset: number) => void }): number {
    function wrap(callback?: (offset: number) => void): (offset: number) => void {
        return callback ? (offset: number): void => { callback(offset); } : (): void => {};
    }
    const enter = wrap(visitor.enter);
    const leave = wrap(visitor.leave);
    enter(2);
    leave(7);
    return 40;
}

function visitUntil(mode: number): number {
    const stop = new Object();
    let total = 0;
    try {
        const result = visitRange({
            enter: (offset: number): void => {
                total += offset;
                if (mode === 1 || mode === 3) throw stop;
                if (mode === 2) throw new Error("ordinary error");
            },
            leave: (offset: number): void => { total += offset; }
        });
        return result + total;
    } catch (error) {
        if (error !== stop) throw error;
        if (mode === 3) return total + visitUntil(1);
        return total + 10;
    }
}

console.log(visitUntil(0), visitUntil(1), visitUntil(0));
try { visitUntil(2); } catch { console.log("ordinary error propagated"); }
console.log(visitUntil(1), visitUntil(3), visitUntil(0));

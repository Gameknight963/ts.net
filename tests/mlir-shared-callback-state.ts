function visit(begin: () => void, middle: () => void, end: () => void): void {
    for (let i: number = 0; i < 20; i++) {
        begin();
        middle();
        end();
    }
}
function work(): number {
    let current: number = 3;
    visit(() => { current += 4; }, () => { current += 2; }, () => { current += 1; });
    return current;
}
console.log(work());
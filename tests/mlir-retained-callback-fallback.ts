let saved: (() => void) | undefined;
function retain(callback: () => void): void {
    saved = callback;
}
function work(): number {
    let current: number = 3;
    retain(() => { current += 4; });
    if (saved) saved();
    return current;
}
console.log(work());
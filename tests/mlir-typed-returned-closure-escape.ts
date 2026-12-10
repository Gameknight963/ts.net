export {};

function make(base: number): (value: number) => number {
    return value => {
        base += value;
        return base;
    };
}

const callback = make(7);
console.log(callback(1), callback(2));

function wrapResult(action: () => void): () => void {
    return () => action();
}
console.log(wrapResult(() => 17)());

function replaceNotice(action: (value: number) => void): (value: number) => void {
    const wrapped = (value: number): void => { action(value); };
    action = (value: number): void => { console.log("replacement", value); };
    return wrapped;
}
const replaced = replaceNotice((value: number): void => { console.log("original", value); });
replaced(2);

function escapedNotice(value: number): void { console.log("escaped", value); }
function wrapEscaped(action: (value: number) => void): (value: number) => void {
    return (value: number): void => { action(value); };
}
const notices = [escapedNotice];
wrapEscaped(escapedNotice)(3);
notices[0](4);

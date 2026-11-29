export {};
function sum(count: number, offset: number): number {
    let total = offset;
    for (let i = 0; i < count; i++) {
        if (i === 3) continue;
        if (i > 10) break;
        total += i;
    }
    return total;
}
function nested(): number {
    let total = 0;
    for (let i = 0; i < 4; ++i) {
        for (let j = 0; j < 5; j++) {
            if (j === 2) continue;
            total += i * 10 + j;
            if (j === 3) break;
        }
    }
    return total;
}
function loops(): number {
    let i = 0;
    let total = 0;
    while (i < 3) {
        total += ++i;
    }
    do {
        --i;
        if (i === 1) continue;
        total += i;
    } while (i > 0);
    return total;
}
function branch(n: number): number {
    if (n < 0) return -n;
    else return n + 1;
}
function fib(n: number): number {
    if (n < 2) return n;
    return fib(n - 1) + fib(n - 2);
}
console.log(sum(100, 5));
console.log(sum(0, 7));
console.log(sum(1.5, 0));
console.log(nested());
console.log(loops());
console.log(branch(-4));
console.log(branch(4));
console.log(fib(10));

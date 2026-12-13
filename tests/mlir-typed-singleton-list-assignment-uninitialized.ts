export {};

interface Row { value: number }

function count(assign: boolean): number {
    let rows!: Row[];
    if (assign) rows = [{ value: 7 }];
    return rows.length;
}

console.log(count(true));
try {
    count(false);
} catch {
    console.log("caught");
}

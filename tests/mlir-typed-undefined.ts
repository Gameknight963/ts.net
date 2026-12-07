export {};

function numberOr(value: number | undefined): number {
    return value ?? 7;
}

function booleanOr(value?: boolean): boolean {
    return value ?? true;
}

function returnMissing(): number | undefined {
    return;
}

function effect(): number {
    console.log("evaluated");
    return 9;
}

console.log(numberOr(undefined));
console.log(numberOr(void effect()));
console.log(numberOr(returnMissing()));
console.log(numberOr(0));
console.log(booleanOr());
console.log(booleanOr(undefined));
console.log(booleanOr(false));
console.log(undefined);
console.log(undefined, "value");

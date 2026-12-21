function classify(value: boolean | number): string {
    return typeof value;
}

function forward(value: boolean = undefined as unknown as boolean): string {
    return classify(value);
}

console.log(forward());

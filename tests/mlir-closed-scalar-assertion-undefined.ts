function classify(value: boolean | number): string {
    return typeof value;
}

function forward(value?: boolean): string {
    return classify(value as boolean);
}

console.log(forward());

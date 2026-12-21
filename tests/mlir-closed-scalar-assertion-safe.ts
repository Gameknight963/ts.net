function classify(value: any): string {
    return typeof value;
}

function forward(value: boolean): string {
    return classify(value as boolean);
}

console.log(forward(true), forward(false));

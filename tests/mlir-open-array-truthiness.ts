function arrayTruthy(value: any): boolean {
    return !!value;
}

console.log(arrayTruthy([]), arrayTruthy(null), arrayTruthy(0));

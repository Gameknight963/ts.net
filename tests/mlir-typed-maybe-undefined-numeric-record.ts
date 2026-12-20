function make(value: number | undefined) {
    const result = { value: value === undefined ? 0 : +value };
    result.value = value as number;
    return result;
}

const present = make(4);
const missing = make(undefined);
console.log(present.value, missing.value === undefined);

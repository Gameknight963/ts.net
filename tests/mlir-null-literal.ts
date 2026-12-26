function createNull(_text: string): null {
    const value: null = null;
    return value;
}

function acceptsNull(value: null): boolean {
    return value === null;
}

console.log(acceptsNull(createNull("item")));
console.log(typeof createNull("item"));

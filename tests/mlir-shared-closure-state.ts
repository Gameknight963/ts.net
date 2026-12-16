function createCursor(initialPosition: number) {
    let position = initialPosition;
    let token = "";

    function advance(value: string): number {
        position += value.length;
        token += value;
        return position;
    }

    function current(): string {
        return token;
    }

    function reset(): void {
        position = initialPosition;
        token = "";
    }

    return { advance, current, reset };
}

const first = createCursor(2);
const second = createCursor(10);

console.log(first.advance("ab"), first.current());
first.reset();
console.log(first.advance("x"), first.current(), second.current());

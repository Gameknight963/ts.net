interface Entry {
    value: number;
}

interface Visitor {
    start?: (value: number) => void;
    report?: (value: number) => void;
}

function dispatch(visitor: Visitor): void {
    visitor.start?.(3);
    visitor.report?.(7);
}

function parse(errors: Entry[]): number {
    let current: { value: number; children: Entry[] } = { value: 0, children: [] };

    function add(value: Entry): Entry {
        current.children.push(value);
        return value;
    }

    function update(value: number): void {
        current.value += value;
    }

    dispatch({
        start: (value: number): void => {
            add({ value });
            update(value);
        },
        report: (value: number): void => {
            errors.push({ value });
        }
    });

    return current.value + current.children[0].value + errors[0].value;
}

console.log(parse([]));
